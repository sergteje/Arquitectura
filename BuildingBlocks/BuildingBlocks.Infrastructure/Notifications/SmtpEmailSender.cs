using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>MailKit SMTP implementation of <see cref="IEmailSender"/>.</summary>
/// <param name="options">The email notification options.</param>
/// <param name="logger">The logger.</param>
public sealed class SmtpEmailSender(
    IOptions<EmailNotificationOptions> options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    /// <inheritdoc />
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;

        if (string.IsNullOrWhiteSpace(settings.Host)
            || string.IsNullOrWhiteSpace(settings.From)
            || message.Recipients.Count == 0)
        {
            throw new InvalidOperationException(
                "Notifications are enabled but Notifications:Email:Host, From or the recipients for this event are not configured.");
        }

        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(settings.From));
        foreach (var recipient in message.Recipients)
        {
            mime.To.Add(MailboxAddress.Parse(recipient));
        }

        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder
        {
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody
        }.ToMessageBody();

        using var client = new SmtpClient();
        // Email content and SMTP credentials must never cross an unencrypted connection.
        // Port 465 uses implicit TLS; other submission ports must support STARTTLS.
        var security = settings.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        await client.ConnectAsync(settings.Host, settings.Port, security, cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.UserName))
        {
            await client.AuthenticateAsync(
                System.Text.Encoding.UTF8,
                new System.Net.NetworkCredential(settings.UserName, settings.Password),
                cancellationToken);
        }

        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(mime), cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);

        logger.LogInformation("Email sent to {RecipientCount} recipients", message.Recipients.Count);
    }
}
