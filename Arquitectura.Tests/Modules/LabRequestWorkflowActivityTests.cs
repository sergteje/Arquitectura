using System.Collections.Concurrent;
using System.Diagnostics;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Infrastructure.Behaviors;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Diagnostics;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestWorkflowActivityTests
{
    private const long Org = 9007199254740993L, Request = 9007199254741011L;
    private const int Actor = 42;
    private const string Version = "AABBCCDDEEFF0011", Key = "Workflow.PrivateKey";
    private const string EventName = "resultus.workflow.operation";

    private static TransitionLabRequestHandler Handler(Mock<ILabRequestTransitionRepository> repo)
    {
        var user = new Mock<ICurrentUser>(MockBehavior.Strict);
        user.SetupGet(x => x.IsAuthenticated).Returns(true);
        user.SetupGet(x => x.UserId).Returns(Actor);
        return new(user.Object, repo.Object);
    }

    private static TransitionLabRequestCommand Command(string action = "approve", long organization = Org)
        => new(organization, Request, action, Key, new(Version));

    private static LabRequestTransitionSnapshot Snapshot(string state = "submitted", int creator = 21)
        => new(Org, Request, creator, 22, state, Version);

    private static LabRequestTransitionDto Receipt(string state)
        => new(Org.ToString(), Request.ToString(), state, "1122334455667788",
            new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));

    private static void SetupLoad(Mock<ILabRequestTransitionRepository> repo, string action,
        Result<LabRequestTransitionSnapshot> result, CancellationToken token)
        => repo.Setup(x => x.LoadAsync(Actor, Org, Request, action, token)).ReturnsAsync(result);

    private static void SetupCommit(Mock<ILabRequestTransitionRepository> repo, string action,
        Result<LabRequestTransitionDto> result, CancellationToken token)
    {
        var plan = LabRequestTransitionRules.Plan(action).ShouldSucceed();
        repo.Setup(x => x.TransitionAsync(Actor, Org, Request, plan, Key,
            It.Is<byte[]>(bytes => bytes.SequenceEqual(Convert.FromHexString(Version))), token)).ReturnsAsync(result);
    }

    private static void VerifyNoCommit(Mock<ILabRequestTransitionRepository> repo)
        => repo.Verify(x => x.TransitionAsync(It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
            It.IsAny<LabRequestTransitionPlan>(), It.IsAny<string>(), It.IsAny<byte[]>(),
            It.IsAny<CancellationToken>()), Times.Never);

    private static void VerifyOneCommit(Mock<ILabRequestTransitionRepository> repo, string action, CancellationToken token)
    {
        repo.Verify(x => x.LoadAsync(Actor, Org, Request, action, token), Times.Once);
        repo.Verify(x => x.TransitionAsync(Actor, Org, Request, It.IsAny<LabRequestTransitionPlan>(), Key,
            It.IsAny<byte[]>(), token), Times.Once);
        repo.VerifyNoOtherCalls();
    }

    private sealed class RecordedActivity : IDisposable
    {
        private readonly ActivitySource _source = new("Arquitectura.Tests.WorkflowActivity." + Guid.NewGuid());
        private readonly ActivityListener _listener;
        public Activity Activity { get; }

        public RecordedActivity(ActivitySamplingResult sampling = ActivitySamplingResult.AllDataAndRecorded)
        {
            _listener = new ActivityListener
            {
                ShouldListenTo = source => source == _source,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
                SampleUsingParentId = (ref ActivityCreationOptions<string> _) => sampling
            };
            ActivitySource.AddActivityListener(_listener);
            Activity = _source.StartActivity("workflow-probe", ActivityKind.Internal)
                ?? throw new InvalidOperationException("The selected sampling mode must create an activity.");
        }

        public void Dispose()
        {
            Activity.Dispose();
            _listener.Dispose();
            _source.Dispose();
        }
    }

    private static (string Operation, string Kind, string Path)[] SuccessEvents(bool separation, bool failedCommit = false)
    {
        var events = new List<(string, string, string)>
        {
            ("Workflow", "Started", "workflow"),
            ("Step", "Started", "0"), ("Step", "Succeeded", "0"),
            ("Step", "Started", "1"), ("Step", "Succeeded", "1"),
            ("Branch", "Started", "2")
        };
        if (separation)
        {
            events.Add(("Step", "Started", "2/true/0"));
            events.Add(("Step", "Succeeded", "2/true/0"));
        }

        events.Add(("Branch", "Succeeded", "2"));
        events.Add(("Step", "Started", "3"));
        events.Add(("Step", failedCommit ? "Failed" : "Succeeded", "3"));
        events.Add(("Workflow", failedCommit ? "Failed" : "Succeeded", "workflow"));
        return events.ToArray();
    }

    private static void AssertEvents(Activity activity, params (string Operation, string Kind, string Path)[] expected)
    {
        var events = activity.Events.Where(e => e.Name == EventName).ToArray();
        var actual = new List<(string, string, string)>();
        foreach (var e in events)
        {
            var tags = e.Tags.ToArray();
            Assert.Equal(new[] { "resultus.workflow.operation", "resultus.workflow.kind", "resultus.workflow.path" },
                tags.Select(t => t.Key));
            var operation = Assert.IsType<string>(tags[0].Value);
            var kind = Assert.IsType<string>(tags[1].Value);
            var path = Assert.IsType<string>(tags[2].Value);
            Assert.InRange(path.Length, 1, 128);
            foreach (var value in new[] { operation, kind, path })
            {
                Assert.DoesNotContain("Private", value, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(Version, value);
                Assert.DoesNotContain(Org.ToString(), value);
                Assert.DoesNotContain(Request.ToString(), value);
            }
            actual.Add((operation, kind, path));
        }
        Assert.Equal(expected, actual.ToArray());
    }

    [Theory]
    [InlineData("approve", "submitted", "approved", true)]
    [InlineData("reject", "submitted", "rejected", true)]
    [InlineData("execute", "approved", "executed", false)]
    public async Task SampledWorkflowRecordsActualOrderedOperationsAndPreservesReceipt(
        string action, string original, string target, bool separation)
    {
        using var recording = new RecordedActivity();
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var receipt = Receipt(target);
        SetupLoad(repo, action, Result<LabRequestTransitionSnapshot>.Success(Snapshot(original)), token);
        SetupCommit(repo, action, Result<LabRequestTransitionDto>.Success(receipt), token);

        var result = await Handler(repo).Handle(Command(action), token);

        Assert.Same(receipt, result.ShouldSucceed());
        VerifyOneCommit(repo, action, token);
        Assert.True(recording.Activity.IsAllDataRequested);
        AssertEvents(recording.Activity, SuccessEvents(separation));
        Assert.Empty(recording.Activity.TagObjects);
        Assert.Same(recording.Activity, Activity.Current);
    }

    [Fact]
    public async Task SeparationFailureStopsAtBranchAndKeepsDomainError()
    {
        using var recording = new RecordedActivity();
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        SetupLoad(repo, "approve", Result<LabRequestTransitionSnapshot>.Success(Snapshot(creator: Actor)), token);

        var result = await Handler(repo).Handle(Command(), token);

        Assert.Equal("LAB_REQUEST_SEPARATION_REQUIRED", result.ShouldFail().Error.Code);
        VerifyNoCommit(repo);
        repo.Verify(x => x.LoadAsync(Actor, Org, Request, "approve", token), Times.Once);
        repo.VerifyNoOtherCalls();
        AssertEvents(recording.Activity,
            ("Workflow", "Started", "workflow"),
            ("Step", "Started", "0"), ("Step", "Succeeded", "0"),
            ("Step", "Started", "1"), ("Step", "Succeeded", "1"),
            ("Branch", "Started", "2"),
            ("Step", "Started", "2/true/0"), ("Step", "Failed", "2/true/0"),
            ("Branch", "Failed", "2"), ("Workflow", "Failed", "workflow"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SnapshotOrCommitFailureKeepsOriginalDomainErrorAndNeverRetries(bool loadFails)
    {
        using var recording = new RecordedActivity();
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var error = loadFails ? LabRequestErrors.NotFound() : LabRequestErrors.Conflict();
        SetupLoad(repo, "approve", loadFails
            ? Result<LabRequestTransitionSnapshot>.Failure(error)
            : Result<LabRequestTransitionSnapshot>.Success(Snapshot()), token);
        if (!loadFails)
            SetupCommit(repo, "approve", Result<LabRequestTransitionDto>.Failure(error), token);

        var result = await Handler(repo).Handle(Command(), token);

        Assert.Equal(error, result.ShouldFail().Error);
        if (loadFails)
        {
            VerifyNoCommit(repo);
            repo.Verify(x => x.LoadAsync(Actor, Org, Request, "approve", token), Times.Once);
            repo.VerifyNoOtherCalls();
            AssertEvents(recording.Activity,
                ("Workflow", "Started", "workflow"),
                ("Step", "Started", "0"), ("Step", "Succeeded", "0"),
                ("Step", "Started", "1"), ("Step", "Failed", "1"),
                ("Workflow", "Failed", "workflow"));
        }
        else
        {
            VerifyOneCommit(repo, "approve", token);
            AssertEvents(recording.Activity, SuccessEvents(true, failedCommit: true));
        }
    }

    [Fact]
    public async Task InvalidScopeStopsBeforeRepositoryAndRecordsOnlyValidationStep()
    {
        using var recording = new RecordedActivity();
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);

        var result = await Handler(repo).Handle(Command(organization: 0), TestContext.Current.CancellationToken);

        Assert.Equal("ORGANIZATION_SCOPE_REQUIRED", result.ShouldFail().Error.Code);
        repo.VerifyNoOtherCalls();
        AssertEvents(recording.Activity,
            ("Workflow", "Started", "workflow"), ("Step", "Started", "0"),
            ("Step", "Failed", "0"), ("Workflow", "Failed", "workflow"));
    }

    [Fact]
    public async Task CallerCancellationDuringLoadPreservesExceptionAndTokenWithoutCommit()
    {
        using var recording = new RecordedActivity();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var original = new OperationCanceledException("Private cancellation marker", caller.Token);
        repo.Setup(x => x.LoadAsync(Actor, Org, Request, "approve", caller.Token))
            .Returns(() =>
            {
                caller.Cancel();
                return Task.FromException<Result<LabRequestTransitionSnapshot>>(original);
            });

        var thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            Assert.True((await Handler(repo).Handle(Command(), caller.Token)).IsSuccess);
        });

        Assert.Same(original, thrown);
        Assert.Equal(caller.Token, thrown.CancellationToken);
        repo.Verify(x => x.LoadAsync(Actor, Org, Request, "approve", caller.Token), Times.Once);
        VerifyNoCommit(repo);
        repo.VerifyNoOtherCalls();
        AssertEvents(recording.Activity,
            ("Workflow", "Started", "workflow"),
            ("Step", "Started", "0"), ("Step", "Succeeded", "0"),
            ("Step", "Started", "1"), ("Step", "Cancelled", "1"),
            ("Workflow", "Cancelled", "workflow"));
    }

    [Fact]
    public async Task PreCancelledCallerNeverReachesAnyStep()
    {
        using var recording = new RecordedActivity();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        caller.Cancel();
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);

        var thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            Assert.True((await Handler(repo).Handle(Command(), caller.Token)).IsSuccess);
        });

        Assert.Equal(caller.Token, thrown.CancellationToken);
        repo.VerifyNoOtherCalls();
        AssertEvents(recording.Activity,
            ("Workflow", "Started", "workflow"), ("Workflow", "Cancelled", "workflow"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnrecordedOrAbsentActivityRetainsOrdinaryWorkflowResult(bool propagationOnly)
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var recording = propagationOnly ? new RecordedActivity(ActivitySamplingResult.PropagationData) : null;
            if (recording is not null)
                Assert.False(recording.Activity.IsAllDataRequested);
            else
                Assert.Null(Activity.Current);
            var token = TestContext.Current.CancellationToken;
            var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
            var receipt = Receipt("approved");
            SetupLoad(repo, "approve", Result<LabRequestTransitionSnapshot>.Success(Snapshot()), token);
            SetupCommit(repo, "approve", Result<LabRequestTransitionDto>.Success(receipt), token);

            var result = await Handler(repo).Handle(Command(), token);

            Assert.Same(receipt, result.ShouldSucceed());
            VerifyOneCommit(repo, "approve", token);
            if (recording is not null)
                Assert.Empty(recording.Activity.Events);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public async Task ExistingMediatorDiagnosticsActivityOwnsWorkflowEventsWithoutExtraSpan()
    {
        using var parent = new RecordedActivity();
        var stopped = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ResultDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.TraceId == parent.Activity.TraceId)
                    stopped.Enqueue(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);
        var token = TestContext.Current.CancellationToken;
        var repo = new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var receipt = Receipt("approved");
        SetupLoad(repo, "approve", Result<LabRequestTransitionSnapshot>.Success(Snapshot()), token);
        SetupCommit(repo, "approve", Result<LabRequestTransitionDto>.Success(receipt), token);
        var handler = Handler(repo);
        var diagnostics = new DiagnosticsBehavior<TransitionLabRequestCommand, LabRequestTransitionDto>();

        var result = await diagnostics.Handle(Command(), handler.Handle, token);

        Assert.Same(receipt, result.ShouldSucceed());
        VerifyOneCommit(repo, "approve", token);
        var mediator = Assert.Single(stopped);
        Assert.Equal(parent.Activity.SpanId, mediator.ParentSpanId);
        Assert.Equal("mediator TransitionLabRequestCommand", mediator.DisplayName);
        Assert.True(Assert.IsType<bool>(mediator.GetTagItem("resul_tus.success")));
        AssertEvents(mediator, SuccessEvents(true));
        Assert.Empty(parent.Activity.Events);
        Assert.Same(parent.Activity, Activity.Current);
    }
}
