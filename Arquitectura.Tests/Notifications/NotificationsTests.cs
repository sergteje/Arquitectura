using Arquitectura.Host.Web.Notifications;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Behaviors;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ResulTus;
using System.Linq.Expressions;
using Xunit;

namespace Arquitectura.Tests.Notifications;

public class FailureAlertDeduplicatorTests
{
    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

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

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.Parse("2026-12-22T10:00:00Z");

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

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
        bool enabled = true)
    {
        var options = Options.Create(new EmailNotificationOptions
        {
            Enabled = enabled,
            DeduplicationWindowMinutes = 15
        });
        var clock = new FakeTimeProvider();
        var deduplicator = new FailureAlertDeduplicator(clock);
        var jobs = new CapturingJobQueue();
        var queue = new BackgroundJobFailureAlertQueue(
            options,
            deduplicator,
            jobs,
            NullLogger<BackgroundJobFailureAlertQueue>.Instance);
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
        var (queue, jobs, _) = CreateQueue();
        jobs.Fail = true;

        queue.Invoking(q => q.Enqueue(CreateAlert())).Should().NotThrow();
        jobs.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Enabled_EnqueuesOneJobPerWindowAndCarriesOccurrenceCount()
    {
        var (queue, jobs, clock) = CreateQueue();

        queue.Enqueue(CreateAlert());
        queue.Enqueue(CreateAlert());
        queue.Enqueue(CreateAlert());

        jobs.Calls.Should().ContainSingle();
        PayloadOf(jobs.Calls[0]).OccurrenceCount.Should().Be(1);

        clock.Advance(TimeSpan.FromMinutes(15));
        queue.Enqueue(CreateAlert());

        jobs.Calls.Should().HaveCount(2);
        PayloadOf(jobs.Calls[1]).OccurrenceCount.Should().Be(3);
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
        var job = new SendFailureAlertJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            NullLogger<SendFailureAlertJob>.Instance);

        await job.ExecuteAsync(CreateAlert());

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
        var job = new SendFailureAlertJob(
            sender.Object,
            new EmailTemplateRenderer(),
            options,
            NullLogger<SendFailureAlertJob>.Instance);

        await job.ExecuteAsync(CreateAlert());

        sender.Verify(x => x.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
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
            queue);

        return await behavior.Handle(
            new TestRequest(),
            (_, _) => ValueTask.FromResult(result),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ActionableFailure_EnqueuesAlert()
    {
        var queue = new CapturingQueue();
        var failure = Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseUnavailable()));

        _ = await HandleAsync(failure, queue);

        queue.Alerts.Should().ContainSingle();
        queue.Alerts[0].Code.Should().Be("DATABASE_UNAVAILABLE");
        queue.Alerts[0].Type.Should().Be(ErrorType.Unexpected);
        queue.Alerts[0].Source.Should().Be(nameof(TestRequest));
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
}
