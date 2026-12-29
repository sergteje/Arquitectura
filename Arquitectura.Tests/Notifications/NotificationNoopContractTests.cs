using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Notifications;

public sealed class NotificationNoopContractTests
{
    [Fact]
    public void EmailMessagePreservesSyntheticContent()
    {
        string[] recipients = ["one@example.invalid", "two@example.invalid"];
        var message = new EmailMessage(recipients, "subject", "<p>Body</p>", "Body");

        message.Recipients.Should().Equal(recipients);
        message.Subject.Should().Be("subject");
        message.HtmlBody.Should().Be("<p>Body</p>");
        message.TextBody.Should().Be("Body");
    }

    [Fact]
    public void NullFailureQueueAcceptsSyntheticAlert()
    {
        IFailureAlertQueue queue = new NullFailureAlertQueue();
        var alert = new FailureAlert("SYNTHETIC", ErrorType.Unexpected, "fixture", null, null, null, null, null, null,
            DateTimeOffset.UnixEpoch);

        var enqueue = () => queue.Enqueue(alert);
        enqueue.Should().NotThrow();
    }

    [Fact]
    public void NullLifecycleQueueAcceptsSyntheticEvent()
    {
        IJobLifecycleEventQueue queue = new NullJobLifecycleEventQueue();
        var jobEvent = new JobLifecycleEvent("1", "fixture", "run", "queue", JobLifecycleOutcome.Succeeded,
            DateTimeOffset.UnixEpoch, 1, null);

        var enqueue = () => queue.Enqueue(jobEvent);
        enqueue.Should().NotThrow();
    }
}
