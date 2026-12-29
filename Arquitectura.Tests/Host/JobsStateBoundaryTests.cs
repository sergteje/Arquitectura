using Arquitectura.Host.Web.Jobs;
using FluentAssertions;
using Hangfire;
using Hangfire.States;
using Hangfire.Storage;
using Hangfire.Storage.Monitoring;
using Moq;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class JobsStateBoundaryTests
{
    [Fact]
    public void FailedJobs_PagingAcceptsInclusiveLimitsAndPreservesValidationMessages()
    {
        var store = new Mock<IHangfireJobsStore>(MockBehavior.Strict);
        var service = new HangfireJobsService(store.Object, Mock.Of<IRecurringJobManager>(), Mock.Of<IBackgroundJobClient>());

        var failure = service.GetFailedJobs(-1, 201).ShouldFail();
        failure.Error.Code.Should().Be("VALIDATION_ERROR");
        failure.ValidationErrors!.Issues.Select(issue => (issue.Field, issue.Message)).Should().Equal(
            ("from", "from must be zero or greater"),
            ("count", "count must be between 1 and 200"));
        store.Verify(x => x.GetFailedJobs(It.IsAny<int>(), It.IsAny<int>()), Times.Never);

        var first = new FailedJobsPageDto(0, 0, 1, []);
        var last = new FailedJobsPageDto(0, 42, 200, []);
        store.Setup(x => x.GetFailedJobs(0, 1)).Returns(first);
        store.Setup(x => x.GetFailedJobs(42, 200)).Returns(last);
        service.GetFailedJobs(0, 1).ShouldSucceed().Should().BeSameAs(first);
        service.GetFailedJobs(42, 200).ShouldSucceed().Should().BeSameAs(last);
        store.Verify(x => x.GetFailedJobs(0, 1), Times.Once);
        store.Verify(x => x.GetFailedJobs(42, 200), Times.Once);
    }

    [Fact]
    public void TriggerRecurringJob_RequiresAnExactMatchAmongMultipleOrEmptySchedules()
    {
        var store = new Mock<IHangfireJobsStore>(MockBehavior.Strict);
        var recurring = new Mock<IRecurringJobManager>(MockBehavior.Strict);
        recurring.Setup(x => x.Trigger("cleanup"));
        var service = new HangfireJobsService(store.Object, recurring.Object, Mock.Of<IBackgroundJobClient>());
        store.Setup(x => x.GetRecurringJobs()).Returns(
        [
            new RecurringJobSummaryDto("report", null, null, null, null, null, null, null, null, null, null, false),
            new RecurringJobSummaryDto("cleanup", null, null, null, null, null, null, null, null, null, null, false)
        ]);

        service.TriggerRecurringJob("cleanup").ShouldSucceed().Should().Be(new JobActionResponse("cleanup", "Triggered"));
        service.TriggerRecurringJob("Cleanup").ShouldFail().Error.Code.Should().Be("RECURRING_JOB_NOT_FOUND");

        store.Setup(x => x.GetRecurringJobs()).Returns([]);
        service.TriggerRecurringJob("cleanup").ShouldFail().Error.Code.Should().Be("RECURRING_JOB_NOT_FOUND");
        recurring.Verify(x => x.Trigger("cleanup"), Times.Once);
        recurring.VerifyNoOtherCalls();
    }

    [Fact]
    public void RetryJob_WithWhitespaceQueueUsesDefaultAndExpectedCurrentState()
    {
        var store = new Mock<IHangfireJobsStore>(MockBehavior.Strict);
        var client = new Mock<IBackgroundJobClient>(MockBehavior.Strict);
        var service = new HangfireJobsService(store.Object, Mock.Of<IRecurringJobManager>(), client.Object);
        store.Setup(x => x.GetJob("42")).Returns(new JobDetailsSummaryDto(
            "42", "Type", "Method", " ", null, null, "Failed", []));
        client.Setup(x => x.ChangeState("42", It.Is<EnqueuedState>(state => state.Queue == "default"), "Failed")).Returns(true);

        service.RetryJob("42").ShouldSucceed().Should().Be(new JobActionResponse("42", "Enqueued"));

        client.Verify(x => x.ChangeState("42", It.Is<EnqueuedState>(state => state.Queue == "default"), "Failed"), Times.Once);
        client.VerifyNoOtherCalls();
    }

    [Fact]
    public void GetJob_NullHistoryReturnsEmptyHistoryAndAuthoritativeState()
    {
        var monitoring = new Mock<IMonitoringApi>(MockBehavior.Strict);
        var connection = new Mock<IStorageConnection>(MockBehavior.Strict);
        monitoring.Setup(x => x.JobDetails("42")).Returns(new JobDetailsDto { History = null! });
        connection.Setup(x => x.GetStateData("42")).Returns(new StateData { Name = "Processing" });
        connection.Setup(x => x.Dispose());
        var store = new HangfireJobsStore(new SyntheticJobStorage(monitoring.Object, connection.Object));

        var details = store.GetJob("42");

        details.Should().NotBeNull();
        details!.History.Should().BeEmpty();
        details.CurrentState.Should().Be("Processing");
        connection.Verify(x => x.GetStateData("42"), Times.Once);
        connection.Verify(x => x.Dispose(), Times.Once);
    }

    private sealed class SyntheticJobStorage(IMonitoringApi monitoring, IStorageConnection connection) : JobStorage
    {
        public override IMonitoringApi GetMonitoringApi() => monitoring;
        public override IStorageConnection GetConnection() => connection;
    }
}
