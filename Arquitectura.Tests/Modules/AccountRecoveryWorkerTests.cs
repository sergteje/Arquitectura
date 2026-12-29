using System.Threading.Channels;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.Auth.Infrastructure.Auth;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using Xunit;
using WarningLogger = Arquitectura.Tests.Modules.AccountRecoveryWorkerTests.WarningLogger;

namespace Arquitectura.Tests.Modules;

public sealed class AccountRecoveryWorkerTests
{
    [Fact]
    public async Task Worker_QueuesUnknownAndKnownAddressesWithoutPersistingRawToken()
    {
        var ct = TestContext.Current.CancellationToken;
        var email = $"worker-{Guid.NewGuid():N}@example.invalid";
        var unknown = $"unknown-{Guid.NewGuid():N}@example.invalid";
        var mailbox = new FakeSender();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var hash = string.Empty;
        repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, It.IsAny<string>(), unknown,
                null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string?>.Success(null));
        repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, It.IsAny<string>(), email,
                null, null, It.IsAny<CancellationToken>()))
            .Callback<AccountTokenPurpose, string, string?, int?, Guid?, CancellationToken>((_, verifier, _, _, _, _) => hash = verifier)
            .ReturnsAsync(Result<string?>.Success(email));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        using var provider = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton<IEmailSender>(mailbox)
            .BuildServiceProvider();
        using var worker = new AccountRecoveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccountRecoveryOptions { Enabled = true }),
            Options.Create(new EmailNotificationOptions()), environment.Object, NullLogger<AccountRecoveryWorker>.Instance);
        await worker.StartAsync(ct);
        try
        {
            worker.RequestPasswordReset(unknown);
            worker.RequestPasswordReset(email);
            var message = await mailbox.Messages.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            message.Recipients.Should().ContainSingle().Which.Should().Be(email);
            const string marker = "http://localhost:5173/login#reset=";
            var index = message.TextBody.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(index >= 0);
            var raw = message.TextBody.Substring(index + marker.Length, 64);
            Assert.True(AccountToken.IsWellFormed(raw));
            Assert.True(hash == AccountToken.Hash(raw) && hash != raw, "The repository must receive only the verifier.");
            message.Subject.Should().Be("Restablece tu contraseña");
            message.TextBody.Should().Contain(message.Subject);
            message.HtmlBody.Should().Contain(message.Subject).And.Contain(marker + raw);
            repository.VerifyAll();
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }

    [Fact]
    public async Task DisabledWorker_DropsRequestsWithoutOpeningScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var scopes = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        using var worker = new AccountRecoveryWorker(scopes.Object,
            Options.Create(new AccountRecoveryOptions()), Options.Create(new EmailNotificationOptions()),
            environment.Object, NullLogger<AccountRecoveryWorker>.Instance);
        await worker.StartAsync(ct);
        var execution = worker.ExecuteTask;
        Assert.NotNull(execution);
        await execution.WaitAsync(TimeSpan.FromSeconds(5), ct);
        worker.RequestPasswordReset("fixture@example.invalid");
        worker.RequestEmailVerification(1, Guid.NewGuid());
        await worker.StopAsync(ct);
        scopes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SaturatedQueue_ReturnsWithoutWaitingAndLogsOnlyGenericWarning()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, It.IsAny<string>(), It.IsAny<string>(),
                null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string?>.Success("fixture@example.invalid"));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        var sender = new BlockingSender();
        using var provider = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton<IEmailSender>(sender)
            .BuildServiceProvider();
        var logger = new WarningLogger();
        using var worker = new AccountRecoveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccountRecoveryOptions { Enabled = true }), Options.Create(new EmailNotificationOptions()),
            environment.Object, logger);
        await worker.StartAsync(ct);
        try
        {
            worker.RequestPasswordReset("fixture@example.invalid");
            await sender.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            for (var i = 0; i < 130; i++) worker.RequestPasswordReset($"queue-{i}@example.invalid");
            var warning = await logger.Warnings.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            warning.Should().Be("Account-link delivery queue is full.");
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }

    [Theory]
    [InlineData(0, "AUTH_ACCOUNT_DELIVERY_FAILED: Account-link delivery failed (IOException).", LogLevel.Warning)]
    [InlineData(1, "AUTH_ACCOUNT_DELIVERY_UNEXPECTED: Account-link worker encountered an unexpected failure (InvalidOperationException).", LogLevel.Error)]
    [InlineData(2, "AUTH_ACCOUNT_DELIVERY_FAILED: Account-link delivery failed (OperationCanceledException).", LogLevel.Warning)]
    public async Task TransportException_DoesNotLogMailOrTokenAndWorkerContinues(int kind, string expected, LogLevel level)
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, It.IsAny<string>(), It.IsAny<string>(),
                null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string?>.Success("fixture@example.invalid"));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        var sender = new FailOnceSender(kind);
        using var provider = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton<IEmailSender>(sender)
            .BuildServiceProvider();
        var logger = new WarningLogger();
        using var worker = new AccountRecoveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccountRecoveryOptions { Enabled = true }), Options.Create(new EmailNotificationOptions()),
            environment.Object, logger);
        await worker.StartAsync(ct);
        try
        {
            worker.RequestPasswordReset("fixture@example.invalid");
            var warning = await logger.Warnings.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            warning.Should().Be(expected);
            logger.LastLevel.Should().Be(level);
            worker.RequestPasswordReset("fixture@example.invalid");
            await sender.Delivered.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }


    [Fact]
    public void RecoveryDeliveryRequiresDevelopmentEnvironmentAndExplicitOptIn()
    {
        foreach (var (environmentName, enabled) in new[] { ("Development", true), ("Development", false),
            ("Production", true), ("Production", false), ("Staging", true) })
        {
            var scopes = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
            using var worker = new AccountRecoveryWorker(scopes.Object,
                Options.Create(new AccountRecoveryOptions { Enabled = enabled }), Options.Create(new EmailNotificationOptions()),
                environment.Object, NullLogger<AccountRecoveryWorker>.Instance);
            worker.Enabled.Should().Be(enabled && environmentName == "Development");
            scopes.VerifyNoOtherCalls();
        }
    }

    [Fact]
    public async Task VerificationDeliveryUsesSignedSessionAndPurposeBoundLinkWithSyntheticTransport()
    {
        var ct = TestContext.Current.CancellationToken;
        const int userId = 42;
        var session = Guid.NewGuid();
        // Reserved test address, delivered exclusively to the in-memory fake sender.
        const string recipient = "fixture@example.test";
        var mailbox = new FakeSender();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var hash = string.Empty;
        repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.EmailVerification, It.IsAny<string>(), null,
                userId, session, It.IsAny<CancellationToken>()))
            .Callback<AccountTokenPurpose, string, string?, int?, Guid?, CancellationToken>((_, verifier, _, _, _, _) => hash = verifier)
            .ReturnsAsync(Result<string?>.Success(recipient));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        using var provider = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton<IEmailSender>(mailbox)
            .BuildServiceProvider();
        using var worker = new AccountRecoveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccountRecoveryOptions { Enabled = true }), Options.Create(new EmailNotificationOptions()),
            environment.Object, NullLogger<AccountRecoveryWorker>.Instance);
        await worker.StartAsync(ct);
        try
        {
            worker.RequestEmailVerification(userId, session);
            var message = await mailbox.Messages.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            message.Recipients.Should().ContainSingle().Which.Should().Be(recipient);
            message.Subject.Should().Be("Verifica tu correo electrónico");
            const string marker = "http://localhost:5173/login#verify=";
            var index = message.TextBody.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(index >= 0);
            var raw = message.TextBody.Substring(index + marker.Length, 64);
            Assert.True(AccountToken.IsWellFormed(raw));
            Assert.True(hash == AccountToken.Hash(raw) && hash != raw, "The repository must receive only the verifier.");
            message.TextBody.Should().Contain(message.Subject);
            message.HtmlBody.Should().Contain(message.Subject).And.Contain(marker + raw);
            repository.VerifyAll();
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }

    private sealed class BlockingSender : IEmailSender
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }

    private sealed class FailOnceSender(int kind) : IEmailSender
    {
        private int attempts;
        public TaskCompletionSource Delivered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw kind switch
                {
                    0 => new IOException(message.TextBody),
                    1 => new InvalidOperationException(message.TextBody),
                    _ => new OperationCanceledException(message.TextBody)
                };
            }
            Delivered.TrySetResult();
            return Task.CompletedTask;
        }
    }

    internal sealed class WarningLogger : ILogger<AccountRecoveryWorker>
    {
        public Channel<string> Warnings { get; } = Channel.CreateUnbounded<string>();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public LogLevel LastLevel { get; private set; }
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            LastLevel = logLevel;
            Warnings.Writer.TryWrite(formatter(state, exception));
        }
    }

    private sealed class FakeSender : IEmailSender
    {
        public Channel<EmailMessage> Messages { get; } = Channel.CreateUnbounded<EmailMessage>();
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) =>
            Messages.Writer.WriteAsync(message, cancellationToken).AsTask();
    }
}

public sealed class AccountRecoverySmtpBoundaryTests
{
    [Theory]
    [InlineData("smtp.example.invalid", "recipient@example.invalid", false)]
    [InlineData("localhost", "recipient@example.com", true)]
    [InlineData("127.0.0.1", "recipient@example.com", true)]
    public async Task ConcreteSmtpTransport_NeverRelaysRemoteOrToNonsyntheticRecipient(
        string host, string email, bool lookupExpected)
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        if (lookupExpected)
            repository.Setup(x => x.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, It.IsAny<string>(), email,
                    null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<string?>.Success(email));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        var smtpOptions = Options.Create(new EmailNotificationOptions { Host = host });
        var sender = new SmtpEmailSender(smtpOptions, NullLogger<SmtpEmailSender>.Instance);
        using var provider = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton<IEmailSender>(sender)
            .BuildServiceProvider();
        var logger = new WarningLogger();
        using var worker = new AccountRecoveryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AccountRecoveryOptions { Enabled = true }), smtpOptions, environment.Object, logger);
        await worker.StartAsync(ct);
        try
        {
            worker.RequestPasswordReset(email);
            var warning = await logger.Warnings.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            warning.Should().Be(lookupExpected
                ? "Account-link delivery requires a synthetic lab recipient."
                : "Account-link delivery requires a loopback SMTP transport.");
            repository.VerifyAll();
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }
}
