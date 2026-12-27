using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestTransitionTests
{
    private const long Org=9007199254740993L, Request=9007199254741011L;
    private const string Version="AABBCCDDEEFF0011";

    private static Mock<ICurrentUser> Current(int? actor=42,bool authenticated=true)
    {
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(authenticated);
        current.SetupGet(x=>x.UserId).Returns(actor);
        return current;
    }

    private static TransitionLabRequestCommand Command(string? action="approve",string? key="Workflow.Key",string? version=Version,
        long organization=Org,long id=Request)=>new(organization,id,action,key,new(version));
    private static LabRequestTransitionSnapshot Snapshot(string state="submitted",int creator=21,int submitter=22)
        =>new(Org,Request,creator,submitter,state,Version);

    [Theory]
    [InlineData("approve","submitted","approved","requests.approve",true)]
    [InlineData("reject","submitted","rejected","requests.approve",true)]
    [InlineData("execute","approved","executed","requests.execute",false)]
    public async Task ActualWorkflowValidatesLoadsDecidesAndCommitsOnlyOnce(string action,string source,string target,string permission,bool separation)
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var calls=new List<string>();
        var plan=new LabRequestTransitionPlan(action,permission,source,target,separation);
        OrganizationPermissionCodes.IsKnown(permission).Should().BeTrue();
        var receipt=new LabRequestTransitionDto(Org.ToString(),Request.ToString(),target,"1122334455667788",DateTimeOffset.UtcNow);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,action,token)).Callback(()=>calls.Add("load"))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(Snapshot(source)));
        repo.Setup(x=>x.TransitionAsync(42,Org,Request,plan,"Workflow.Key",
            It.Is<byte[]>(x=>x.SequenceEqual(Convert.FromHexString(Version))),token))
            .Callback(()=>calls.Add("commit")).ReturnsAsync(Result<LabRequestTransitionDto>.Success(receipt));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(action),token)).ShouldSucceed().Should().BeSameAs(receipt);
        calls.Should().Equal("load","commit");
        repo.VerifyAll();
    }

    [Fact]
    public async Task ExecuteUsesItsOwnPermissionAndDoesNotRunApprovalSeparationBranch()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        var receipt=new LabRequestTransitionDto(Org.ToString(),Request.ToString(),"executed","2222333344445555",DateTimeOffset.UtcNow);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,"execute",token)).ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(Snapshot("approved",42,42)));
        repo.Setup(x=>x.TransitionAsync(42,Org,Request,new LabRequestTransitionPlan("execute","requests.execute","approved","executed",false),"Workflow.Key",
            It.IsAny<byte[]>(),token)).ReturnsAsync(Result<LabRequestTransitionDto>.Success(receipt));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command("execute"),token)).ShouldSucceed().Should().BeSameAs(receipt);
        repo.VerifyAll();
    }

    [Fact]
    public async Task ObservedStateOrVersionMayHaveAdvancedButTheAtomicReceiptAuthorityStillRuns()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        // Original approval succeeded; the request has since been executed. The workflow must
        // ask the SQL transaction to check the original key, not reject the snapshot as stale.
        var snapshot=Snapshot("executed") with { Version="1111111111111111" };
        var receipt=new LabRequestTransitionDto(Org.ToString(),Request.ToString(),"approved","2222222222222222",DateTimeOffset.UtcNow);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,"approve",token)).ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(snapshot));
        repo.Setup(x=>x.TransitionAsync(42,Org,Request,It.IsAny<LabRequestTransitionPlan>(),"Workflow.Key",
            It.Is<byte[]>(x=>x.SequenceEqual(Convert.FromHexString(Version))),token)).ReturnsAsync(Result<LabRequestTransitionDto>.Success(receipt));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(),token)).ShouldSucceed().Should().BeSameAs(receipt);
        repo.VerifyAll();
    }

    [Theory]
    [InlineData("approve",42,22)]
    [InlineData("approve",21,42)]
    [InlineData("reject",42,22)]
    [InlineData("reject",21,42)]
    public async Task RequesterOrSubmitterCannotApproveOrRejectEvenWithAuthorizedSnapshot(string action,int creator,int submitter)
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,action,token)).ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(Snapshot("submitted",creator,submitter)));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(action),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_SEPARATION_REQUIRED");
        repo.Verify(x=>x.TransitionAsync(It.IsAny<int>(),It.IsAny<long>(),It.IsAny<long>(),It.IsAny<LabRequestTransitionPlan>(),
            It.IsAny<string>(),It.IsAny<byte[]>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task WorkflowPreservesOriginalDomainErrorsAndNeverRetriesOrCompensatesCommittedSql()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        repo.SetupSequence(x=>x.LoadAsync(42,Org,Request,"approve",token))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Failure(LabRequestErrors.Forbidden()))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Failure(LabRequestErrors.NotFound()))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(Snapshot()));
        repo.Setup(x=>x.TransitionAsync(42,Org,Request,It.IsAny<LabRequestTransitionPlan>(),"Workflow.Key",
            It.IsAny<byte[]>(),token)).ReturnsAsync(Result<LabRequestTransitionDto>.Failure(LabRequestErrors.Conflict()));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_NOT_FOUND");
        (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_CONFLICT");
        repo.Verify(x=>x.TransitionAsync(42,Org,Request,It.IsAny<LabRequestTransitionPlan>(),"Workflow.Key",It.IsAny<byte[]>(),token),Times.Once);
    }

    [Fact]
    public async Task InvalidCommandsAndUnauthenticatedActorsCannotReachSnapshotOrMutation()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        foreach(var current in new[]{Current(42,false),Current(null),Current(0)})
        {
            var handler=new TransitionLabRequestHandler(current.Object,repo.Object);
            (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        }
        var authorized=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await authorized.Handle(Command(organization:0),token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        foreach(var invalid in new[]{Command(action:"APPROVE"),Command(action:null),Command(key:null),Command(key:"bad/key"),
            Command(version:null),Command(version:"invalid"),Command(id:0),Command() with { Body=null! }})
            (await authorized.Handle(invalid,token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CorruptNullSnapshotCannotReachTheMutationStep()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,"approve",token)).ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(null!));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("DATABASE_ERROR");
        repo.Verify(x=>x.TransitionAsync(It.IsAny<int>(),It.IsAny<long>(),It.IsAny<long>(),It.IsAny<LabRequestTransitionPlan>(),
            It.IsAny<string>(),It.IsAny<byte[]>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task CorruptNullReceiptCannotBecomeSuccessfulWorkflowResponse()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,"approve",token)).ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(Snapshot()));
        repo.Setup(x=>x.TransitionAsync(42,Org,Request,It.IsAny<LabRequestTransitionPlan>(),"Workflow.Key",It.IsAny<byte[]>(),token))
            .ReturnsAsync(Result<LabRequestTransitionDto>.Success(null!));
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        (await handler.Handle(Command(),token)).ShouldFail().Error.Code.Should().Be("DATABASE_ERROR");
        repo.VerifyAll();
    }

    [Fact]
    public async Task WorkflowCancellationPropagatesWithoutMutationOrRetry()
    {
        var token=TestContext.Current.CancellationToken;
        var repo=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        repo.Setup(x=>x.LoadAsync(42,Org,Request,"approve",token)).ThrowsAsync(new OperationCanceledException());
        var handler=new TransitionLabRequestHandler(Current().Object,repo.Object);
        var run=async()=>await handler.Handle(Command(),token);
        await run.Should().ThrowAsync<OperationCanceledException>();
        repo.Verify(x=>x.TransitionAsync(It.IsAny<int>(),It.IsAny<long>(),It.IsAny<long>(),It.IsAny<LabRequestTransitionPlan>(),
            It.IsAny<string>(),It.IsAny<byte[]>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public void TransitionValidatorRecognizesOnlyCommandActionsAndExactWireFields()
    {
        var validator=new TransitionLabRequestValidator();
        foreach (var action in new[] {"approve","reject","execute"})
            validator.TestValidate(Command(action:action,key:"A",version:Version.ToLowerInvariant())).IsValid.Should().BeTrue();
        validator.TestValidate(Command(id:0)).ShouldHaveValidationErrorFor(x=>x.RequestId);
        validator.TestValidate(Command(action:"approved")).ShouldHaveValidationErrorFor(x=>x.Action);
        validator.TestValidate(Command(action:null)).ShouldHaveValidationErrorFor(x=>x.Action);
        validator.TestValidate(Command(key:"bad/key")).ShouldHaveValidationErrorFor(x=>x.IdempotencyKey)
            .WithMessage("A 1–128 character ASCII idempotency key is required.");
        validator.TestValidate(Command() with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        validator.TestValidate(Command(version:"AABBCCDDEEFF001G")).ShouldHaveValidationErrorFor(x=>x.Body.Version)
            .WithMessage("An exact 16-hex-character version is required.");
    }

    [Fact]
    public void HistoryActionsAndPersistedStatesHaveDistinctExactAllowlists()
    {
        // History events are not commands, and a draft is a persisted state, not an event.
        foreach (var action in new[] {"created","updated","submitted","approved","rejected","executed"})
            LabRequestTransitionRules.IsHistoryAction(action).Should().BeTrue();
        foreach (var state in new[] {"draft","submitted","approved","rejected","executed"})
            LabRequestTransitionRules.IsState(state).Should().BeTrue();
        foreach (var invalid in new string?[] {null,"","APPROVED","unknown","approve","reject","execute"})
        {
            LabRequestTransitionRules.IsHistoryAction(invalid).Should().BeFalse();
            LabRequestTransitionRules.IsState(invalid).Should().BeFalse();
        }
        LabRequestTransitionRules.IsHistoryAction("draft").Should().BeFalse();
        LabRequestTransitionRules.IsState("created").Should().BeFalse();
        LabRequestTransitionRules.IsState("updated").Should().BeFalse();
    }
}
