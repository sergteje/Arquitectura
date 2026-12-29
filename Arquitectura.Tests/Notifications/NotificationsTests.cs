using Arquitectura.Host.Web.Notifications;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Behaviors;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.Options;
using Moq;
using ResulTus;
using ResulTus.Testing;
using StackExchange.Redis;
using System.Linq.Expressions;
using Xunit;

namespace Arquitectura.Tests.Notifications;

public class FailureAlertDeduplicatorTests
{
    private static FailureAlert Alert(string code = "INTERNAL_ERROR", string? stackFrame = "at Foo()", string source = "Source") =>
        new(code, ErrorType.Unexpected, source, stackFrame, null, null, null, null, null, DateTimeOffset.UtcNow);

    [Fact]
    public void FirstAlertSendsAndDuplicatesAreSuppressed()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var deduplicator = new FailureAlertDeduplicator(clock);
        var window = TimeSpan.FromMinutes(15);

        var first = deduplicator.Register(Alert(), window);
        first.ShouldSend.Should().BeTrue();
        first.OccurrenceCount.Should().Be(1);

        var second = deduplicator.Register(Alert(), window);
        second.ShouldSend.Should().BeFalse();
        second.OccurrenceCount.Should().Be(2);

        var third = deduplicator.Register(Alert(), window);
        third.ShouldSend.Should().BeFalse();
        third.OccurrenceCount.Should().Be(3);
    }

    [Fact]
    public void NextAlertAfterTheWindowIncludesSuppressedOccurrences()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var deduplicator = new FailureAlertDeduplicator(clock);
        var window = TimeSpan.FromMinutes(15);

        deduplicator.Register(Alert(), window).ShouldSend.Should().BeTrue();
        deduplicator.Register(Alert(), window).ShouldSend.Should().BeFalse();
        deduplicator.Register(Alert(), window).ShouldSend.Should().BeFalse();

        clock.Advance(TimeSpan.FromMinutes(15));
        var next = deduplicator.Register(Alert(), window);

        next.ShouldSend.Should().BeTrue();
        next.OccurrenceCount.Should().Be(3);
    }

    [Fact]
    public void DifferentCodeOrStackFrameAreIndependentKeys()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var deduplicator = new FailureAlertDeduplicator(clock);
        var window = TimeSpan.FromMinutes(15);

        deduplicator.Register(Alert(code: "CODE_A"), window).ShouldSend.Should().BeTrue();
        deduplicator.Register(Alert(code: "CODE_B"), window).ShouldSend.Should().BeTrue();
        deduplicator.Register(Alert(code: "CODE_A", stackFrame: "at Bar()"), window).ShouldSend.Should().BeTrue();
        deduplicator.Register(Alert(code: "CODE_A", stackFrame: null, source: "OtherSource"), window).ShouldSend.Should().BeTrue();
    }

    [Fact]
    public void KeyUsesExactCodeAndNonblankStackFrameOrSource()
    {
        FailureAlertDeduplicator.KeyFor(Alert("CODE", "frame", "ignored")).Should().Be("CODE|frame");
        FailureAlertDeduplicator.KeyFor(Alert("CODE", null, "source")).Should().Be("CODE|source");
        FailureAlertDeduplicator.KeyFor(Alert("CODE", " ", "source")).Should().Be("CODE|source");
        Action nullAlert = () => FailureAlertDeduplicator.KeyFor(null!);
        nullAlert.Should().Throw<ArgumentNullException>();
        var deduplicator = new FailureAlertDeduplicator(new FakeTimeProvider());
        Action blank = () => deduplicator.Register(" ", TimeSpan.FromMinutes(1));
        blank.Should().Throw<ArgumentException>();
        deduplicator.Register("Case", TimeSpan.FromMinutes(1)).ShouldSend.Should().BeTrue();
        deduplicator.Register("case", TimeSpan.FromMinutes(1)).ShouldSend.Should().BeTrue();
    }

    [Fact]
    public void PruningAtCapacityDropsExpiredEntriesButRetainsUnexpiredCounts()
    {
        var clock = new FakeTimeProvider();
        var deduplicator = new FailureAlertDeduplicator(clock);
        var window = TimeSpan.FromMinutes(1);
        deduplicator.Register("old", window).ShouldSend.Should().BeTrue();
        deduplicator.Register("old", window).ShouldSend.Should().BeFalse();
        clock.Advance(TimeSpan.FromSeconds(30));
        for (var index = 0; index < 499; index++)
            deduplicator.Register($"key-{index}", window).ShouldSend.Should().BeTrue();
        deduplicator.Register("key-0", window).OccurrenceCount.Should().Be(2);

        clock.Advance(TimeSpan.FromSeconds(30));
        var expired = deduplicator.Register("old", window);
        expired.ShouldSend.Should().BeTrue();
        expired.OccurrenceCount.Should().Be(1);
        var retained = deduplicator.Register("key-0", window);
        retained.ShouldSend.Should().BeFalse();
        retained.OccurrenceCount.Should().Be(3);
    }
}

public class EmailTemplateRendererTests
{
    private static FailureAlertEmail CreateAlert() => new(
        Code: "INTERNAL_ERROR",
        Type: "Unexpected",
        Source: "GET /boom",
        StackFrame: "at Foo() <b>",
        Method: "GET",
        Path: "/boom",
        UserId: 42,
        CorrelationId: "corr-1",
        TraceId: "trace-1",
        OccurredAt: new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
        OccurrenceCount: 3);

    [Fact]
    public void RenderFailureAlert_EncodesHtmlAndKeepsPlainText()
    {
        var renderer = new EmailTemplateRenderer();

        var rendered = renderer.RenderFailureAlert(CreateAlert());

        rendered.Subject.Should().Be("Failure alert: INTERNAL_ERROR (GET /boom)");
        rendered.HtmlBody.Should().Contain("INTERNAL_ERROR");
        rendered.HtmlBody.Should().Contain("at Foo() &lt;b&gt;");
        rendered.HtmlBody.Should().NotContain("<b>");
        rendered.HtmlBody.Should().Contain(">3<");
        rendered.TextBody.Should().Contain("at Foo() <b>");
        rendered.TextBody.Should().Contain("Occurrences since previous alert: 3");
        rendered.TextBody.Should().Contain("corr-1");
        rendered.TextBody.Should().Contain("trace-1");
    }

    [Fact]
    public void RenderFailureAlert_DoesNotExpandTokensInValues()
    {
        var renderer = new EmailTemplateRenderer();
        var rendered = renderer.RenderFailureAlert(CreateAlert() with { StackFrame = "{{Code}} <b>" });

        rendered.HtmlBody.Should().Contain("{{Code}} &lt;b&gt;");
        rendered.TextBody.Should().Contain("{{Code}} <b>");
    }

    [Fact]
    public void FailureAlertRendersEverySafeFieldInBothRepresentations()
    {
        var alert = CreateAlert();
        var rendered = new EmailTemplateRenderer().RenderFailureAlert(alert);
        var fields = new (string Label, string Value)[]
        {
            ("Error code", "INTERNAL_ERROR"), ("Error type", "Unexpected"), ("Source", "GET /boom"),
            ("First stack frame", "at Foo() <b>"), ("HTTP method", "GET"), ("HTTP path", "/boom"),
            ("User id", "42"), ("Correlation id", "corr-1"), ("Trace id", "trace-1"),
            ("Occurred at (UTC)", "2026-12-22T10:00:00.0000000+00:00"), ("Occurrences since previous alert", "3")
        };
        AssertFields(rendered, fields);
    }

    [Fact]
    public void FailureAlertRendersExplicitAbsentMetadataAndAnonymousUser()
    {
        var rendered = new EmailTemplateRenderer().RenderFailureAlert(CreateAlert() with
        {
            StackFrame = null, Method = null, Path = null, UserId = null, CorrelationId = null, TraceId = null
        });
        AssertFields(rendered, [
            ("First stack frame", "n/a"), ("HTTP method", "n/a"), ("HTTP path", "n/a"),
            ("User id", "anonymous"), ("Correlation id", "n/a"), ("Trace id", "n/a")
        ]);
    }

    [Fact]
    public void RenderingRejectsMissingPayloads()
    {
        var renderer = new EmailTemplateRenderer();
        Action missingFailure = () => renderer.RenderFailureAlert(null!);
        Action missingJob = () => renderer.RenderJobLifecycle(null!);
        missingFailure.Should().Throw<ArgumentNullException>();
        missingJob.Should().Throw<ArgumentNullException>();
    }

    private static void AssertFields(RenderedEmail rendered, IEnumerable<(string Label, string Value)> fields)
    {
        foreach (var (label, value) in fields)
        {
            rendered.TextBody.Should().Contain($"{label}: {value}");
            rendered.HtmlBody.Should().Contain($"<strong>{label}</strong></td><td>{System.Net.WebUtility.HtmlEncode(value)}</td>");
        }
    }
}

public class BackgroundJobFailureAlertQueueTests
{
    private static FailureAlert CreateAlert(string code = "INTERNAL_ERROR") => new(
        code,
        ErrorType.Unexpected,
        "Request",
        StackFrame: "at Foo()",
        Method: null,
        Path: null,
        UserId: null,
        CorrelationId: null,
        TraceId: null,
        OccurredAt: DateTimeOffset.UtcNow);

    private sealed class CapturingJobQueue : IBackgroundJobQueue
    {
        public List<Expression> Calls { get; } = [];

        public bool Fail { get; set; }

        public string Enqueue<TJob>(Expression<Func<TJob, Task>> methodCall)
        {
            if (Fail)
            {
                throw new InvalidOperationException("Background job processing is not configured.");
            }

            Calls.Add(methodCall);
            return $"job-{Calls.Count}";
        }
    }

    private static FailureAlertEmail PayloadOf(Expression expression)
    {
        var call = (MethodCallExpression)((LambdaExpression)expression).Body;
        return (FailureAlertEmail)Expression.Lambda(call.Arguments[0]).Compile().DynamicInvoke()!;
    }

    private static (BackgroundJobFailureAlertQueue Queue, CapturingJobQueue Jobs, FakeTimeProvider Clock) CreateQueue(
        bool enabled = true,
        NotificationEventRecipients? eventRecipients = null,
        ILogger<BackgroundJobFailureAlertQueue>? logger = null)
    {
        var options = Options.Create(new EmailNotificationOptions
        {
            Enabled = enabled,
            DeduplicationWindowMinutes = 15,
            EventRecipients = eventRecipients ?? new NotificationEventRecipients()
        });
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var deduplicator = new FailureAlertDeduplicator(clock);
        var jobs = new CapturingJobQueue();
        var queue = new BackgroundJobFailureAlertQueue(
            options,
            deduplicator,
            jobs,
            logger ?? NullLogger<BackgroundJobFailureAlertQueue>.Instance);
        return (queue, jobs, clock);
    }

    [Fact]
    public void KillSwitchDisabled_DoesNotEnqueue()
    {
        var (queue, jobs, _) = CreateQueue(enabled: false);

        queue.Enqueue(CreateAlert());

        jobs.Calls.Should().BeEmpty();
    }

    [Fact]
    public void EnqueueFailure_IsLoggedAndSwallowed()
    {
        var logger = new RecordingLogger<BackgroundJobFailureAlertQueue>();
        var (queue, jobs, _) = CreateQueue(logger: logger);
        jobs.Fail = true;

        queue.Invoking(q => q.Enqueue(CreateAlert())).Should().NotThrow();
        jobs.Calls.Should().BeEmpty();
        var entry = Assert.Single(logger.Entries);
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void Enabled_EnqueuesOneJobPerWindowAndCarriesOccurrenceCount()
    {
        var logger = new RecordingLogger<BackgroundJobFailureAlertQueue>();
        var (queue, jobs, clock) = CreateQueue(logger: logger);

        queue.Enqueue(CreateAlert());
        queue.Enqueue(CreateAlert());
        clock.Advance(TimeSpan.FromMinutes(1));
        queue.Enqueue(CreateAlert());

        jobs.Calls.Should().ContainSingle();
        PayloadOf(jobs.Calls[0]).OccurrenceCount.Should().Be(1);

        logger.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Debug);

        clock.Advance(TimeSpan.FromMinutes(14));
        queue.Enqueue(CreateAlert());

        jobs.Calls.Should().HaveCount(2);
        PayloadOf(jobs.Calls[1]).OccurrenceCount.Should().Be(3);
    }

    [Fact]
    public void EventOverrideDisablesEnqueueAndNullInputRemainsProgrammerError()
    {
        var (queue, jobs, _) = CreateQueue(eventRecipients: new NotificationEventRecipients { FailureAlert = [] });
        queue.Enqueue(CreateAlert());
        Assert.Equal("alert", Assert.Throws<ArgumentNullException>(() => queue.Enqueue(null!)).ParamName);
        jobs.Calls.Should().BeEmpty();
    }

}

public class SendFailureAlertJobTests
{
    private static FailureAlertEmail CreateAlert() => new(
        "INTERNAL_ERROR",
        "Unexpected",
        "Request",
        "at Foo()",
        "GET",
        "/boom",
        7,
        "corr-1",
        "trace-1",
        DateTimeOffset.Parse("2026-12-22T10:00:00Z"),
        1);

    [Fact]
    public async Task Enabled_SendsRenderedMessageToConfiguredRecipients()
    {
        var sender = new Mock<IEmailSender>();
        EmailMessage? captured = null;
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => captured = message)
            .Returns(Task.CompletedTask);
        var options = Options.Create(new EmailNotificationOptions
        {
            Enabled = true,
            Recipients = ["ops@example.com", "dev@example.com"]
        });
        var logger = new RecordingLogger<SendFailureAlertJob>();
        var job = new SendFailureAlertJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            logger);

        await job.ExecuteAsync(CreateAlert());

        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Information);
        captured.Should().NotBeNull();
        captured!.Recipients.Should().Equal("ops@example.com", "dev@example.com");
        captured.Subject.Should().Contain("INTERNAL_ERROR");
        captured.HtmlBody.Should().Contain("INTERNAL_ERROR");
        captured.TextBody.Should().Contain("/boom");
    }

    [Fact]
    public async Task Disabled_SkipsSending()
    {
        var sender = new Mock<IEmailSender>();
        var options = Options.Create(new EmailNotificationOptions { Enabled = false, Recipients = ["ops@example.com"] });
        var logger = new RecordingLogger<SendFailureAlertJob>();
        var job = new SendFailureAlertJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            logger);

        await job.ExecuteAsync(CreateAlert());

        var eventDisabled = new SendFailureAlertJob(sender.Object, new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions
            {
                Enabled = true, Recipients = ["ops@example.com"],
                EventRecipients = new NotificationEventRecipients { FailureAlert = [] }
            }), logger);
        await eventDisabled.ExecuteAsync(CreateAlert());

        sender.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        logger.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task SenderFailure_PropagatesForHangfireRetries()
    {
        var sender = new Mock<IEmailSender>();
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));
        var options = Options.Create(new EmailNotificationOptions { Enabled = true, Recipients = ["ops@example.com"] });
        var job = new SendFailureAlertJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            NullLogger<SendFailureAlertJob>.Instance);

        var act = () => job.ExecuteAsync(CreateAlert());

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task NullAlertIsRejectedBeforeSending()
    {
        var sender = new Mock<IEmailSender>(MockBehavior.Strict);
        var job = new SendFailureAlertJob(sender.Object, new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions { Enabled = true }), NullLogger<SendFailureAlertJob>.Instance);
        var exception = await Assert.ThrowsAsync<ArgumentNullException>(() => job.ExecuteAsync(null!));
        exception.ParamName.Should().Be("alert");
        sender.VerifyNoOtherCalls();
    }

}

public class SmtpEmailSenderTests
{
    [Fact]
    public async Task SendAsync_WhenEnabledWithoutConfiguration_Throws()
    {
        var sender = new SmtpEmailSender(
            Options.Create(new EmailNotificationOptions { Enabled = true }),
            NullLogger<SmtpEmailSender>.Instance);

        var act = () => sender.SendAsync(new EmailMessage(["ops@example.com"], "subject", "<p>html</p>", "text"));

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Notifications:Email:Host*");
    }
    [Fact]
    public async Task SendAsync_RelayWithoutStartTlsReceivesNoAuthenticationOrMessage()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var commands = new List<string>();
            var server = ObservePlaintextRelayAsync(listener, commands, cancellation.Token);
            var sender = new SmtpEmailSender(
                Options.Create(new EmailNotificationOptions
                {
                    Enabled = true,
                    Host = "127.0.0.1",
                    Port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port,
                    From = "test@example.invalid",
                    UserName = "synthetic-user",
                    Password = "synthetic-value"
                }),
                NullLogger<SmtpEmailSender>.Instance);

            var act = () => sender.SendAsync(
                new EmailMessage(["recipient@example.invalid"], "test", "<p>text</p>", "text"),
                cancellation.Token);

            await act.Should().ThrowAsync<NotSupportedException>();
            await server;
            commands.Should().ContainSingle()
                .Which.Should().StartWith("EHLO ");
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task ObservePlaintextRelayAsync(
        System.Net.Sockets.TcpListener listener, List<string> commands, CancellationToken token)
    {
        using var socket = await listener.AcceptTcpClientAsync(token);
        await using var stream = socket.GetStream();
        using var reader = new StreamReader(stream);
        await using var writer = new StreamWriter(stream) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 localhost ESMTP");
        while (await reader.ReadLineAsync(token) is { } command)
        {
            commands.Add(command);
            if (command.StartsWith("EHLO ", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("250-localhost");
                // An opportunistic client would authenticate without encryption.
                await writer.WriteLineAsync("250 AUTH PLAIN LOGIN");
            }
            else
            {
                await writer.WriteLineAsync("535 Authentication not permitted");
                break;
            }
        }
    }

}

public class LoggingBehaviorAlertTests
{
    private sealed class TestRequest : IRequest<string>
    {
    }

    private sealed class CapturingQueue : IFailureAlertQueue
    {
        public List<FailureAlert> Alerts { get; } = [];

        public void Enqueue(FailureAlert alert) => Alerts.Add(alert);
    }

    private static async Task<Result<string, RequestError>> HandleAsync(
        Result<string, RequestError> result,
        CapturingQueue queue)
    {
        var behavior = new LoggingBehavior<TestRequest, string>(
            NullLogger<LoggingBehavior<TestRequest, string>>.Instance,
            queue, new FakeTimeProvider());

        return await behavior.Handle(
            new TestRequest(),
            (_, _) => ValueTask.FromResult(result),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ActionableFailure_EnqueuesAlert()
    {
        var queue = new CapturingQueue();
        var requestError = RequestError.From(CommonErrors.DatabaseUnavailable());
        var failure = Result<string, RequestError>.Failure(requestError);

        var instant = new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero).AddTicks(123);
        var clock = new FakeTimeProvider(instant);
        var released = new TaskCompletionSource<Result<string, RequestError>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var behavior = new LoggingBehavior<TestRequest, string>(NullLogger<LoggingBehavior<TestRequest, string>>.Instance,
            queue, clock);

        var pending = behavior.Handle(new TestRequest(), (_, _) => new ValueTask<Result<string, RequestError>>(released.Task),
            TestContext.Current.CancellationToken).AsTask();
        queue.Alerts.Should().BeEmpty();
        clock.Advance(TimeSpan.FromSeconds(2));
        released.SetResult(failure);
        (await pending).ShouldFail().Should().BeSameAs(requestError);

        queue.Alerts.Should().ContainSingle();
        queue.Alerts[0].Code.Should().Be("DATABASE_UNAVAILABLE");
        queue.Alerts[0].Type.Should().Be(ErrorType.Unexpected);
        queue.Alerts[0].Source.Should().Be(nameof(TestRequest));
        queue.Alerts[0].OccurredAt.Should().Be(instant.AddSeconds(2));
        queue.Alerts[0].OccurredAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task ActionableFailure_LogsAtErrorThroughTypedOverload()
    {
        var queue = new CapturingQueue();
        var logger = new RecordingLogger<LoggingBehavior<TestRequest, string>>();
        var behavior = new LoggingBehavior<TestRequest, string>(logger, queue, new FakeTimeProvider());
        var failure = Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseUnavailable()));

        _ = await behavior.Handle(
            new TestRequest(),
            (_, _) => ValueTask.FromResult(failure),
            TestContext.Current.CancellationToken);

        logger.Entries.Should().Contain(entry =>
            entry.Level == LogLevel.Error && entry.Exception == null);
    }

    [Fact]
    public async Task NonActionableFailure_OrSuccess_DoesNotEnqueue()
    {
        var queue = new CapturingQueue();
        var validationFailure = Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseDataInvalid()));

        _ = await HandleAsync(validationFailure, queue);
        _ = await HandleAsync(Result<string, RequestError>.Success("ok"), queue);

        queue.Alerts.Should().BeEmpty();
    }

    [Theory]
    [InlineData(ErrorType.Unauthorized, LogLevel.Information, false)]
    [InlineData(ErrorType.Forbidden, LogLevel.Information, false)]
    [InlineData(ErrorType.NotFound, LogLevel.Information, false)]
    [InlineData(ErrorType.Validation, LogLevel.Information, false)]
    [InlineData(ErrorType.Failure, LogLevel.Error, true)]
    [InlineData(ErrorType.Timeout, LogLevel.Error, true)]
    [InlineData(ErrorType.Unexpected, LogLevel.Error, true)]
    public async Task TypedErrorsPreserveResultLogSeverityAndAlertPolicy(ErrorType type, LogLevel severity, bool actionable)
    {
        var error = type switch
        {
            ErrorType.Unauthorized => Error.Unauthorized("FIXTURE", "fixture"),
            ErrorType.Forbidden => Error.Forbidden("FIXTURE", "fixture"),
            ErrorType.NotFound => Error.NotFound("FIXTURE", "fixture"),
            ErrorType.Validation => Error.Validation("FIXTURE", "fixture"),
            ErrorType.Failure => Error.Failure("FIXTURE", "fixture"),
            ErrorType.Timeout => Error.Timeout("FIXTURE", "fixture"),
            ErrorType.Unexpected => Error.Unexpected("FIXTURE", "fixture"),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var requestError = RequestError.From(error);
        var logger = new RecordingLogger<LoggingBehavior<TestRequest, string>>();
        var queue = new CapturingQueue();
        var clock = new FakeTimeProvider();
        var behavior = new LoggingBehavior<TestRequest, string>(logger, queue, clock);
        var token = TestContext.Current.CancellationToken;

        var result = await behavior.Handle(new TestRequest(),
            (_, ct) =>
            {
                Assert.Equal(token, ct);
                return ValueTask.FromResult(Result<string, RequestError>.Failure(requestError));
            }, token);

        result.ShouldFail().Should().BeSameAs(requestError);
        Assert.Single(logger.Entries, entry => entry.Level == LogLevel.Debug);
        var entry = Assert.Single(logger.Entries, entry => entry.Level != LogLevel.Debug);
        Assert.Equal(severity, entry.Level);
        Assert.Null(entry.Exception);
        if (actionable)
        {
            var alert = Assert.Single(queue.Alerts);
            Assert.Equal(error.Code, alert.Code);
            Assert.Equal(type, alert.Type);
            Assert.Equal(nameof(TestRequest), alert.Source);
            Assert.Equal(clock.GetUtcNow(), alert.OccurredAt);
        }
        else
        {
            Assert.Empty(queue.Alerts);
        }
    }

    [Fact]
    public async Task SuccessHasOnlyDebugLifecycleAndNoAlert()
    {
        var logger = new RecordingLogger<LoggingBehavior<TestRequest, string>>();
        var queue = new CapturingQueue();
        var behavior = new LoggingBehavior<TestRequest, string>(logger, queue, new FakeTimeProvider());
        var result = await behavior.Handle(new TestRequest(),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")), TestContext.Current.CancellationToken);
        result.ShouldSucceed().Should().Be("ok");
        Assert.Equal(2, logger.Entries.Count);
        Assert.All(logger.Entries, entry => Assert.Equal(LogLevel.Debug, entry.Level));
        Assert.Empty(queue.Alerts);
    }

    [Fact]
    public async Task CallerCancellationPropagatesWithoutErrorAlert()
    {
        var logger = new RecordingLogger<LoggingBehavior<TestRequest, string>>();
        var queue = new CapturingQueue();
        var behavior = new LoggingBehavior<TestRequest, string>(logger, queue, new FakeTimeProvider());
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            behavior.Handle(new TestRequest(), (_, ct) => ValueTask.FromCanceled<Result<string, RequestError>>(ct), cancellation.Token).AsTask());
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        var entry = Assert.Single(logger.Entries, entry => entry.Level != LogLevel.Debug);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Null(entry.Exception);
        Assert.Empty(queue.Alerts);
    }

    [Fact]
    public async Task ExceptionalHandlerPropagatesOriginalExceptionAndLogsIt()
    {
        var logger = new RecordingLogger<LoggingBehavior<TestRequest, string>>();
        var queue = new CapturingQueue();
        var behavior = new LoggingBehavior<TestRequest, string>(logger, queue, new FakeTimeProvider());
        var failure = new InvalidOperationException("fixture exception");
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            behavior.Handle(new TestRequest(), (_, _) => ValueTask.FromException<Result<string, RequestError>>(failure),
                TestContext.Current.CancellationToken).AsTask());
        Assert.Same(failure, actual);
        var entry = Assert.Single(logger.Entries, entry => entry.Level != LogLevel.Debug);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Same(failure, entry.Exception);
        Assert.Empty(queue.Alerts);
    }
}

public class EmailNotificationOptionsTests
{
    [Fact]
    public void Recipients_UseEventOverrideOrFallbackAndEmptyDisables()
    {
        var options = new EmailNotificationOptions
        {
            Recipients = ["default@example.com"],
            EventRecipients = new NotificationEventRecipients
            {
                FailureAlert = ["alerts@example.com"],
                JobSucceeded = [],
                JobFailed = ["jobs@example.com"]
            }
        };

        options.ResolveRecipients(NotificationEventKind.FailureAlert).Should().Equal("alerts@example.com");
        options.ResolveRecipients(NotificationEventKind.JobSucceeded).Should().BeEmpty();
        options.ResolveRecipients(NotificationEventKind.JobFailed).Should().Equal("jobs@example.com");
        options.IsEventEnabled(NotificationEventKind.FailureAlert).Should().BeTrue();
        options.IsEventEnabled(NotificationEventKind.JobSucceeded).Should().BeFalse();
        options.IsEventEnabled(NotificationEventKind.JobFailed).Should().BeTrue();

        var defaults = new EmailNotificationOptions { Recipients = ["default@example.com"] };
        defaults.ResolveRecipients(NotificationEventKind.FailureAlert).Should().Equal("default@example.com");
        defaults.IsEventEnabled(NotificationEventKind.FailureAlert).Should().BeTrue();
        defaults.JobEventWindowMinutes.Should().Be(60);
        defaults.UseSharedDeduplication.Should().BeFalse();
    }

    [Fact]
    public void UnconfiguredDeliveryHasNoRecipientsOrCredentialsAndIsDisabled()
    {
        var options = new EmailNotificationOptions();
        options.Enabled.Should().BeFalse();
        options.Host.Should().BeEmpty();
        options.UserName.Should().BeEmpty();
        options.Password.Should().BeEmpty();
        options.From.Should().BeEmpty();
        options.Recipients.Should().BeEmpty();
        options.Port.Should().Be(587);
        options.DeduplicationWindowMinutes.Should().Be(15);
        foreach (var kind in Enum.GetValues<NotificationEventKind>())
        {
            options.ResolveRecipients(kind).Should().BeEmpty();
            options.IsEventEnabled(kind).Should().BeTrue();
        }
    }

    [Fact]
    public void UnknownEventKindDoesNotFallBackToAnyRecipient()
    {
        var options = new EmailNotificationOptions { Recipients = ["fixture@example.invalid"] };
        Action resolve = () => options.ResolveRecipients((NotificationEventKind)99);
        Action isEnabled = () => options.IsEventEnabled((NotificationEventKind)99);
        resolve.Should().Throw<ArgumentOutOfRangeException>().Which.Message.Should().Contain("Unknown notification event kind.");
        isEnabled.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("kind");
    }
}

public class JobLifecycleEmailTests
{
    [Fact]
    public void RenderJobLifecycle_EncodesHtmlAndOmitsPayloads()
    {
        var renderer = new EmailTemplateRenderer();
        var email = new JobLifecycleEmail(
            "42",
            "Sample.Job<b>",
            "RunAsync",
            "exports",
            "Failed",
            new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
            1234,
            "System.InvalidOperationException",
            2);

        var rendered = renderer.RenderJobLifecycle(email);

        rendered.Subject.Should().Be("Background job failed: Sample.Job<b>.RunAsync (42)");
        rendered.HtmlBody.Should().Contain("Sample.Job&lt;b&gt;");
        rendered.HtmlBody.Should().NotContain("<b>");
        rendered.HtmlBody.Should().Contain("System.InvalidOperationException");
        rendered.HtmlBody.Should().Contain(">2<");
        rendered.TextBody.Should().Contain("Job type: Sample.Job<b>");
        rendered.TextBody.Should().Contain("Duration (ms): 1234");
        rendered.TextBody.Should().Contain("Occurrences since previous alert: 2");
    }

    [Fact]
    public void RenderJobLifecycle_DoesNotExpandTokensInValues()
    {
        var renderer = new EmailTemplateRenderer();
        var email = new JobLifecycleEmail(
            "42", "Sample.{{Outcome}}<b>", "RunAsync", "exports", "Succeeded",
            new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), 1234, null, 2);

        var rendered = renderer.RenderJobLifecycle(email);

        rendered.Subject.Should().Be("Background job succeeded: Sample.{{Outcome}}<b>.RunAsync (42)");
        rendered.HtmlBody.Should().Contain("Sample.{{Outcome}}&lt;b&gt;");
        rendered.HtmlBody.Should().Contain("#15803d");
        rendered.TextBody.Should().Contain("Job type: Sample.{{Outcome}}<b>");
    }

    [Fact]
    public void FailedJobRendersEverySafeFieldAndAbsentTimingAndException()
    {
        var email = new JobLifecycleEmail("42", "Sample.Job<b>", "RunAsync", "exports", "Failed",
            new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero), null, null, 2);
        var rendered = new EmailTemplateRenderer().RenderJobLifecycle(email);
        rendered.Subject.Should().Be("Background job failed: Sample.Job<b>.RunAsync (42)");
        rendered.HtmlBody.Should().Contain("color: #b91c1c;");
        var fields = new (string Label, string Value)[]
        {
            ("Outcome", "Failed"), ("Job id", "42"), ("Job type", "Sample.Job<b>"),
            ("Method", "RunAsync"), ("Queue", "exports"), ("Occurred at (UTC)", "2026-12-22T10:00:00.0000000+00:00"),
            ("Duration (ms)", "n/a"), ("Exception type", "n/a"), ("Occurrences since previous alert", "2")
        };
        foreach (var (label, value) in fields)
        {
            rendered.TextBody.Should().Contain($"{label}: {value}");
            rendered.HtmlBody.Should().Contain($"<strong>{label}</strong></td><td>{System.Net.WebUtility.HtmlEncode(value)}</td>");
        }
    }
}

public class BackgroundJobJobLifecycleEventQueueTests
{
    private static JobLifecycleEvent CreateEvent(
        JobLifecycleOutcome outcome = JobLifecycleOutcome.Succeeded,
        string jobType = "Sample.Job",
        string method = "RunAsync") => new(
        "42",
        jobType,
        method,
        "exports",
        outcome,
        DateTimeOffset.Parse("2026-12-22T10:00:00Z"),
        outcome == JobLifecycleOutcome.Succeeded ? 250 : null,
        outcome == JobLifecycleOutcome.Failed ? "System.InvalidOperationException" : null);

    private sealed class CapturingJobQueue : IBackgroundJobQueue
    {
        public List<Expression> Calls { get; } = [];

        public bool Fail { get; set; }

        public string Enqueue<TJob>(Expression<Func<TJob, Task>> methodCall)
        {
            if (Fail)
            {
                throw new InvalidOperationException("Background job processing is not configured.");
            }

            Calls.Add(methodCall);
            return $"job-{Calls.Count}";
        }
    }

    private static JobLifecycleEmail PayloadOf(Expression expression)
    {
        var call = (MethodCallExpression)((LambdaExpression)expression).Body;
        return (JobLifecycleEmail)Expression.Lambda(call.Arguments[0]).Compile().DynamicInvoke()!;
    }

    private static (BackgroundJobJobLifecycleEventQueue Queue, CapturingJobQueue Jobs, FakeTimeProvider Clock) CreateQueue(
        bool enabled = true,
        NotificationEventRecipients? eventRecipients = null,
        ILogger<BackgroundJobJobLifecycleEventQueue>? logger = null)
    {
        var options = Options.Create(new EmailNotificationOptions
        {
            Enabled = enabled,
            Recipients = ["ops@example.com"],
            JobEventWindowMinutes = 15,
            EventRecipients = eventRecipients ?? new NotificationEventRecipients()
        });
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var deduplicator = new FailureAlertDeduplicator(clock);
        var jobs = new CapturingJobQueue();
        var queue = new BackgroundJobJobLifecycleEventQueue(
            options,
            deduplicator,
            jobs,
            logger ?? NullLogger<BackgroundJobJobLifecycleEventQueue>.Instance);
        return (queue, jobs, clock);
    }

    [Fact]
    public void KillSwitchDisabled_DoesNotEnqueue()
    {
        var (queue, jobs, _) = CreateQueue(enabled: false);

        queue.Enqueue(CreateEvent());

        jobs.Calls.Should().BeEmpty();
    }

    [Fact]
    public void EmptyEventRecipients_DisablesOnlyThatOutcome()
    {
        var (queue, jobs, _) = CreateQueue(
            eventRecipients: new NotificationEventRecipients { JobSucceeded = [], JobFailed = null });

        queue.Enqueue(CreateEvent(JobLifecycleOutcome.Succeeded));
        queue.Enqueue(CreateEvent(JobLifecycleOutcome.Failed));

        jobs.Calls.Should().ContainSingle();
        PayloadOf(jobs.Calls[0]).Outcome.Should().Be("Failed");
    }

    [Fact]
    public void RepeatedOutcome_DigestsPerWindowAndKeepsSuccessAndFailureSeparate()
    {
        var logger = new RecordingLogger<BackgroundJobJobLifecycleEventQueue>();
        var (queue, jobs, clock) = CreateQueue(logger: logger);

        queue.Enqueue(CreateEvent());
        clock.Advance(TimeSpan.FromMinutes(1));
        queue.Enqueue(CreateEvent());
        jobs.Calls.Should().ContainSingle();
        PayloadOf(jobs.Calls[0]).OccurrenceCount.Should().Be(1);
        PayloadOf(jobs.Calls[0]).DurationMilliseconds.Should().Be(250);
        PayloadOf(jobs.Calls[0]).Queue.Should().Be("exports");
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Debug);

        queue.Enqueue(CreateEvent(JobLifecycleOutcome.Failed));
        jobs.Calls.Should().HaveCount(2);
        var failed = PayloadOf(jobs.Calls[1]);
        failed.Outcome.Should().Be("Failed");
        failed.ExceptionType.Should().Be("System.InvalidOperationException");
        failed.DurationMilliseconds.Should().BeNull();

        clock.Advance(TimeSpan.FromMinutes(14));
        queue.Enqueue(CreateEvent());
        jobs.Calls.Should().HaveCount(3);
        PayloadOf(jobs.Calls[2]).OccurrenceCount.Should().Be(2);
    }

    [Fact]
    public void EnqueueFailure_IsLoggedAndSwallowed()
    {
        var logger = new RecordingLogger<BackgroundJobJobLifecycleEventQueue>();
        var (queue, jobs, _) = CreateQueue(logger: logger);
        jobs.Fail = true;

        queue.Invoking(q => q.Enqueue(CreateEvent())).Should().NotThrow();
        jobs.Calls.Should().BeEmpty();
        var entry = Assert.Single(logger.Entries);
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void NullLifecycleEventIsRejectedBeforeEnqueue()
    {
        var (queue, jobs, _) = CreateQueue(enabled: false);
        Assert.Equal("jobEvent", Assert.Throws<ArgumentNullException>(() => queue.Enqueue(null!)).ParamName);
        jobs.Calls.Should().BeEmpty();
    }

}

public class SendJobLifecycleEventJobTests
{
    private static JobLifecycleEmail CreateEmail(string outcome) => new(
        "42",
        "Sample.Job",
        "RunAsync",
        "exports",
        outcome,
        DateTimeOffset.Parse("2026-12-22T10:00:00Z"),
        250,
        outcome == "Failed" ? "System.InvalidOperationException" : null,
        1);

    [Fact]
    public async Task Enabled_RoutesRecipientsPerOutcome()
    {
        var sender = new Mock<IEmailSender>();
        var recipients = new List<string[]>();
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => recipients.Add(message.Recipients.ToArray()))
            .Returns(Task.CompletedTask);
        var options = Options.Create(new EmailNotificationOptions
        {
            Enabled = true,
            Recipients = ["default@example.com"],
            EventRecipients = new NotificationEventRecipients
            {
                JobSucceeded = ["ok@example.com"],
                JobFailed = ["fail@example.com"]
            }
        });
        var logger = new RecordingLogger<SendJobLifecycleEventJob>();
        var job = new SendJobLifecycleEventJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            logger);

        await job.ExecuteAsync(CreateEmail("Succeeded"));
        await job.ExecuteAsync(CreateEmail("Failed"));

        logger.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Information);
        recipients.Should().HaveCount(2);
        recipients[0].Should().Equal("ok@example.com");
        recipients[1].Should().Equal("fail@example.com");
    }

    [Fact]
    public async Task DisabledOrEventDisabled_SkipsSending()
    {
        var sender = new Mock<IEmailSender>();
        var logger = new RecordingLogger<SendJobLifecycleEventJob>();
        var enabledJob = new SendJobLifecycleEventJob(
            sender.Object,
            new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions
            {
                Enabled = true,
                Recipients = ["ops@example.com"],
                EventRecipients = new NotificationEventRecipients { JobSucceeded = [] }
            }),
            logger);

        await enabledJob.ExecuteAsync(CreateEmail("Succeeded"));
        var disabledJob = new SendJobLifecycleEventJob(sender.Object, new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions { Enabled = false, Recipients = ["ops@example.com"] }), logger);
        await disabledJob.ExecuteAsync(CreateEmail("Failed"));

        sender.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        logger.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Debug);
    }

    [Fact]
    public async Task SenderFailure_PropagatesForHangfireRetries()
    {
        var sender = new Mock<IEmailSender>();
        sender.Setup(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("smtp down"));
        var job = new SendJobLifecycleEventJob(
            sender.Object,
            new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions { Enabled = true, Recipients = ["ops@example.com"] }),
            NullLogger<SendJobLifecycleEventJob>.Instance);

        var act = () => job.ExecuteAsync(CreateEmail("Failed"));

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task NullLifecyclePayloadIsRejectedBeforeSending()
    {
        var sender = new Mock<IEmailSender>(MockBehavior.Strict);
        var job = new SendJobLifecycleEventJob(sender.Object, new EmailTemplateRenderer(),
            Options.Create(new EmailNotificationOptions { Enabled = true }), NullLogger<SendJobLifecycleEventJob>.Instance);
        var exception = await Assert.ThrowsAsync<ArgumentNullException>(() => job.ExecuteAsync(null!));
        exception.ParamName.Should().Be("email");
        sender.VerifyNoOtherCalls();
    }

}

public class JobLifecycleNotificationFilterTests
{
    public static class TestJobs
    {
        public static Task NotifiableAsync() => Task.CompletedTask;

        [BackgroundJobEventExcluded]
        public static Task ExcludedAsync() => Task.CompletedTask;
    }

    private sealed class CapturingQueue : IJobLifecycleEventQueue
    {
        public List<JobLifecycleEvent> Events { get; } = [];

        public bool Fail { get; set; }

        public void Enqueue(JobLifecycleEvent jobEvent)
        {
            if (Fail)
            {
                throw new InvalidOperationException("queue down");
            }

            Events.Add(jobEvent);
        }
    }

    private sealed class FakeJobStorage : JobStorage
    {
        public override Hangfire.Storage.IMonitoringApi GetMonitoringApi() => throw new NotSupportedException();

        public override IStorageConnection GetConnection() => throw new NotSupportedException();
    }

    private static ApplyStateContext Context(
        string methodName,
        IState state,
        string? queue = "exports")
    {
        var method = typeof(TestJobs).GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;
        var job = new Hangfire.Common.Job(typeof(TestJobs), method, Array.Empty<object>());
        var backgroundJob = new BackgroundJob(
            "42",
            job,
            DateTime.UtcNow,
            queue is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["Queue"] = queue });
        return new ApplyStateContext(
            new FakeJobStorage(),
            Mock.Of<IStorageConnection>(),
            Mock.Of<IWriteOnlyTransaction>(),
            backgroundJob,
            state,
            "Processing");
    }

    [Fact]
    public void SucceededState_EnqueuesSucceededEvent()
    {
        var queue = new CapturingQueue();
        var filter = new JobLifecycleNotificationFilter(queue, NullLogger<JobLifecycleNotificationFilter>.Instance);
        var context = Context("NotifiableAsync", new SucceededState(null, 10, 250));

        filter.OnStateApplied(context, Mock.Of<IWriteOnlyTransaction>());

        var lifecycle = queue.Events.Should().ContainSingle().Subject;
        lifecycle.JobId.Should().Be("42");
        lifecycle.JobType.Should().Be(typeof(TestJobs).FullName);
        lifecycle.Method.Should().Be(nameof(TestJobs.NotifiableAsync));
        lifecycle.Queue.Should().Be("exports");
        lifecycle.Outcome.Should().Be(JobLifecycleOutcome.Succeeded);
        lifecycle.DurationMilliseconds.Should().Be(250);
        lifecycle.ExceptionType.Should().BeNull();
    }

    [Fact]
    public void FailedState_EnqueuesFailedEventWithExceptionTypeOnly()
    {
        var queue = new CapturingQueue();
        var filter = new JobLifecycleNotificationFilter(queue, NullLogger<JobLifecycleNotificationFilter>.Instance);
        var context = Context("NotifiableAsync", new FailedState(new InvalidOperationException("secret")));

        filter.OnStateApplied(context, Mock.Of<IWriteOnlyTransaction>());

        var lifecycle = queue.Events.Should().ContainSingle().Subject;
        lifecycle.Outcome.Should().Be(JobLifecycleOutcome.Failed);
        lifecycle.ExceptionType.Should().Be(typeof(InvalidOperationException).FullName);
        lifecycle.DurationMilliseconds.Should().BeNull();
    }

    [Fact]
    public void ExcludedMethodAndNonTerminalState_AreIgnored()
    {
        var queue = new CapturingQueue();
        var filter = new JobLifecycleNotificationFilter(queue, NullLogger<JobLifecycleNotificationFilter>.Instance);

        filter.OnStateApplied(
            Context("ExcludedAsync", new SucceededState(null, 10, 250)),
            Mock.Of<IWriteOnlyTransaction>());
        filter.OnStateApplied(
            Context("NotifiableAsync", new EnqueuedState()),
            Mock.Of<IWriteOnlyTransaction>());

        queue.Events.Should().BeEmpty();
    }

    [Fact]
    public void QueueFailure_IsLoggedAndConstructingEventsDoesNotThrow()
    {
        var queue = new CapturingQueue { Fail = true };
        var logger = new RecordingLogger<JobLifecycleNotificationFilter>();
        var filter = new JobLifecycleNotificationFilter(queue, logger);
        var context = Context("NotifiableAsync", new SucceededState(null, 10, 250));

        filter.Invoking(f => f.OnStateApplied(context, Mock.Of<IWriteOnlyTransaction>()))
            .Should().NotThrow();
        var entry = Assert.Single(logger.Entries);
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Exception.Should().BeOfType<InvalidOperationException>();
    }

    [Fact]
    public void FilterProvider_SkipsExcludedMethods()
    {
        var filter = new JobLifecycleNotificationFilter(
            new CapturingQueue(),
            NullLogger<JobLifecycleNotificationFilter>.Instance);
        var provider = new JobLifecycleNotificationFilterProvider(filter);
        var excludedMethod = typeof(TestJobs).GetMethod(nameof(TestJobs.ExcludedAsync))!;
        var method = typeof(TestJobs).GetMethod(nameof(TestJobs.NotifiableAsync))!;

        provider.GetFilters(new Hangfire.Common.Job(typeof(TestJobs), method, Array.Empty<object>())).Should().ContainSingle();
        provider.GetFilters(new Hangfire.Common.Job(typeof(TestJobs), excludedMethod, Array.Empty<object>())).Should().BeEmpty();
    }

    [Fact]
    public void MissingOrBlankQueueUsesDefaultAndNullContextIsRejected()
    {
        var queue = new CapturingQueue();
        var filter = new JobLifecycleNotificationFilter(queue, NullLogger<JobLifecycleNotificationFilter>.Instance);
        foreach (var queueName in new string?[] { null, " " })
            filter.OnStateApplied(Context("NotifiableAsync", new SucceededState(null, 10, 250), queueName), Mock.Of<IWriteOnlyTransaction>());
        queue.Events.Should().HaveCount(2).And.OnlyContain(item => item.Queue == "default");

        Assert.Equal("context", Assert.Throws<ArgumentNullException>(() => filter.OnStateApplied(null!, Mock.Of<IWriteOnlyTransaction>())).ParamName);
        var provider = new JobLifecycleNotificationFilterProvider(filter);
        Assert.Equal("job", Assert.Throws<ArgumentNullException>(() => provider.GetFilters(null!).ToArray()).ParamName);
        queue.Events.Should().HaveCount(2);
    }

}

public class RedisFailureAlertDeduplicatorTests
{
    [Fact]
    public void RedisFailure_FallsBackToInMemoryDeduplication()
    {
        var multiplexer = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        var failure = new InvalidOperationException("redis down");
        multiplexer.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object?>())).Throws(failure);
        var logger = new RecordingLogger<RedisFailureAlertDeduplicator>();
        var deduplicator = new RedisFailureAlertDeduplicator(
            multiplexer.Object,
            new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z")),
            logger);
        var window = TimeSpan.FromMinutes(15);

        var first = deduplicator.Register("INTERNAL_ERROR|at Foo()", window);
        var second = deduplicator.Register("INTERNAL_ERROR|at Foo()", window);

        first.ShouldSend.Should().BeTrue();
        first.OccurrenceCount.Should().Be(1);
        second.ShouldSend.Should().BeFalse();
        second.OccurrenceCount.Should().Be(2);
        logger.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Level == LogLevel.Warning && entry.Exception == failure);
        multiplexer.Verify(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object?>()), Times.Exactly(2));
        multiplexer.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(3L, 15, 15L, true, 3)]
    [InlineData(-2L, 15, 15L, false, 2)]
    [InlineData(4L, 0, 1L, true, 4)]
    public void RedisAdapterPassesBoundedKeyClockAndWindowAndMapsSignedCounts(
        long result, int windowMilliseconds, long expectedWindow, bool shouldSend, int expectedCount)
    {
        const string key = "fixture|source";
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-22T10:00:00Z"));
        var expectedNow = clock.GetUtcNow().ToUnixTimeMilliseconds();
        var database = new Mock<IDatabase>(MockBehavior.Strict);
        database.Setup(x => x.ScriptEvaluate(It.IsAny<string>(),
                It.Is<RedisKey[]>(keys => keys.Length == 1 && keys[0] == (RedisKey)("arquitectura:notifications:dedup:" + key)),
                It.Is<RedisValue[]>(args => args.Length == 2 && (long)args[0] == expectedNow && (long)args[1] == expectedWindow),
                CommandFlags.None))
            .Returns(RedisResult.Create((RedisValue)result));
        var multiplexer = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        multiplexer.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object?>())).Returns(database.Object);
        var logger = new RecordingLogger<RedisFailureAlertDeduplicator>();
        var adapter = new RedisFailureAlertDeduplicator(multiplexer.Object, clock, logger);

        var decision = adapter.Register(key, TimeSpan.FromMilliseconds(windowMilliseconds));
        decision.ShouldSend.Should().Be(shouldSend);
        decision.OccurrenceCount.Should().Be(expectedCount);
        database.VerifyAll();
        database.VerifyNoOtherCalls();
        multiplexer.VerifyAll();
        multiplexer.VerifyNoOtherCalls();
        logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public void RedisAdapterRejectsBlankKeyBeforeConnectionAccess()
    {
        var multiplexer = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        var adapter = new RedisFailureAlertDeduplicator(multiplexer.Object, new FakeTimeProvider(),
            NullLogger<RedisFailureAlertDeduplicator>.Instance);
        Action blank = () => adapter.Register(" ", TimeSpan.FromMinutes(1));
        blank.Should().Throw<ArgumentException>();
        multiplexer.VerifyNoOtherCalls();
    }
}
