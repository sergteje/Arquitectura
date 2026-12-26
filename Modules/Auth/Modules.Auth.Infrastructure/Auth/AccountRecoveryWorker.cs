using System.Net;
using System.Threading.Channels;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.Auth.Persistence;
using Modules.Auth.Errors;
using ResulTus;
using Modules.Auth.Services;

namespace Modules.Auth.Infrastructure.Auth;

/// <summary>Bounded, ephemeral account-link request delivery for the development/CI lab.</summary>
/// <remarks>
/// Request processing is deliberately decoupled from account lookup and SMTP so existing and
/// nonexistent addresses, disabled accounts, and queue saturation share the same response.
/// Raw tokens are generated in the worker and never enter a durable job or database.
/// </remarks>
public sealed class AccountRecoveryWorker(
    IServiceScopeFactory scopes,
    IOptions<AccountRecoveryOptions> options,
    IOptions<EmailNotificationOptions> smtpOptions,
    IHostEnvironment environment,
    ILogger<AccountRecoveryWorker> logger) : BackgroundService, IAccountRecoveryRequests
{
    private sealed record Work(AccountTokenPurpose Purpose, string? Email, int? UserId, Guid? SessionId);

    private readonly Channel<Work> queue = Channel.CreateBounded<Work>(new BoundedChannelOptions(128)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait
    });

    /// <inheritdoc />
    public bool Enabled => options.Value.Enabled && environment.IsDevelopment();

    /// <inheritdoc />
    public void RequestPasswordReset(string email) => Enqueue(new Work(AccountTokenPurpose.PasswordReset, email, null, null));

    /// <inheritdoc />
    public void RequestEmailVerification(int userId, Guid sessionId) =>
        Enqueue(new Work(AccountTokenPurpose.EmailVerification, null, userId, sessionId));

    private void Enqueue(Work work)
    {
        if (Enabled && !queue.Writer.TryWrite(work))
            logger.LogWarning("Account-link delivery queue is full.");
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled) return;

        await foreach (var work in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var outcome = await Result.TryAsync(token => DeliverAsync(work, token), ClassifyFailure, stoppingToken);
                if (outcome.TryGetError(out var error))
                    ReportFailure(error);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // A transport-originated cancellation is a delivery failure;
                // cooperative host cancellation must still propagate normally.
                ReportFailure(AuthErrors.AccountDeliveryFailed(nameof(OperationCanceledException)));
            }
        }
    }

    private async Task DeliverAsync(Work work, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        // The lab must never deliver to remote SMTP. A configured test double
        // is preferred; the built-in transport is allowed only on loopback.
        if (emailSender is SmtpEmailSender && !IsLoopbackSmtp(smtpOptions.Value.Host))
        {
            logger.LogWarning("Account-link delivery requires a loopback SMTP transport.");
            return;
        }

        var rawToken = AccountToken.Generate();
        var result = await repository.IssueAccountTokenAsync(work.Purpose, AccountToken.Hash(rawToken),
            work.Email, work.UserId, work.SessionId, cancellationToken);
        if (!result.TryGetValue(out var recipient) || string.IsNullOrWhiteSpace(recipient))
            return;

        if (emailSender is SmtpEmailSender && !recipient.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Account-link delivery requires a synthetic lab recipient.");
            return;
        }

        var reset = work.Purpose == AccountTokenPurpose.PasswordReset;
        var action = reset ? "reset" : "verify";
        var link = new Uri(new Uri(options.Value.FrontendOrigin), $"/login#{action}={rawToken}").AbsoluteUri;
        var subject = reset ? "Restablece tu contraseña" : "Verifica tu correo electrónico";
        var text = $"{subject}: {link}\nSi no lo solicitaste, ignora este mensaje.";
        var html = $"<p>{subject}: <a href=\"{WebUtility.HtmlEncode(link)}\">Abrir enlace</a></p><p>Si no lo solicitaste, ignora este mensaje.</p>";
        await emailSender.SendAsync(new EmailMessage([recipient], subject, html, text), cancellationToken);
    }

    private static Error ClassifyFailure(Exception exception) =>
        exception is IOException or System.Net.Sockets.SocketException or System.Security.Authentication.AuthenticationException
            or TimeoutException or MailKit.CommandException or MailKit.ProtocolException
            ? AuthErrors.AccountDeliveryFailed(exception.GetType().Name)
            : AuthErrors.AccountDeliveryUnexpected(exception.GetType().Name);

    private void ReportFailure(Error error)
    {
        // Exceptions from SMTP can contain addresses, server text or message
        // content. Report only the stable result code and safe exception type.
        logger.Log(error.Type == ErrorType.Unexpected ? LogLevel.Error : LogLevel.Warning,
            "{Code}: {Failure}", error.Code, error.Message);
    }

    private static bool IsLoopbackSmtp(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
}
