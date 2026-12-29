using System.Diagnostics;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Persistence;
using Moq;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestTransitionRepositoryTests
{
    private const long Org=9007199254740993L, Request=9007199254741011L;
    private const string Snapshot="""
        {"organizationId":9007199254740993,"requestId":9007199254741011,"createdByUserId":21,"submittedByUserId":22,
         "state":"submitted","version":"AABBCCDDEEFF0011"}
        """;
    private const string Receipt="""
        {"organizationId":"9007199254740993","requestId":"9007199254741011","state":"approved",
         "version":"1122334455667788","transitionedAtUtc":"2026-12-26T00:00:00Z"}
        """;
    private static readonly LabRequestTransitionPlan Plan=new("approve","requests.approve","submitted","approved",true);

    [Fact]
    public async Task PrivateSnapshotUsesExactActorScopeAndOperationWithoutExposingNotes()
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,Snapshot);
        var units=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        var repo=new LabRequestTransitionRepository(fixture.ConnectionFactory,units.Object,new RecordingLogger<LabRequestTransitionRepository>());
        var snapshot=(await repo.LoadAsync(42,Org,Request,"approve",token)).ShouldSucceed();
        snapshot.OrganizationId.Should().Be(Org);
        snapshot.RequestId.Should().Be(Request);
        snapshot.CreatedByUserId.Should().Be(21);
        snapshot.SubmittedByUserId.Should().Be(22);
        fixture.AssertCommand("dbo.sp_LabRequest_TransitionContext",Org,42);
        fixture.Value("RequestId").Should().Be(Request);
        fixture.Value("Operation").Should().Be("approve");
        fixture.OpenTokens.Should().Equal(token);
        units.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CommitUsesExactlyOneUnitOfWorkAndTheAuthoritativeSqlOperationNotClientState()
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,Receipt);
        fixture.ReturnPersistedInputCorrelation();
        var (unit,factory,transaction)=Unit(fixture,token,true);
        var repo=new LabRequestTransitionRepository(fixture.ConnectionFactory,factory.Object,new RecordingLogger<LabRequestTransitionRepository>());
        var version=Convert.FromHexString("AABBCCDDEEFF0011");
        var receipt=(await repo.TransitionAsync(42,Org,Request,Plan,"K-1",version,token)).ShouldSucceed();
        receipt.State.Should().Be("approved");
        receipt.RequestId.Should().Be(Request.ToString());
        fixture.AssertCommand("dbo.sp_LabRequest_Transition",Org,42);
        fixture.Value("Operation").Should().Be("approve");
        fixture.Value("IdempotencyKey").Should().Be("K-1");
        fixture.Value("ExpectedVersion").Should().BeEquivalentTo(version);
        fixture.AssignedTransaction.Should().BeSameAs(transaction);
        unit.Verify(x=>x.BeginTransactionAsync(token),Times.Once);
        unit.Verify(x=>x.CommitAsync(token),Times.Once);
        unit.Verify(x=>x.RollbackAsync(It.IsAny<CancellationToken>()),Times.Never);
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"LAB_REQUEST_NOT_FOUND")]
    [InlineData(4,"LAB_REQUEST_INVALID")]
    [InlineData(5,"LAB_REQUEST_SEPARATION_REQUIRED")]
    [InlineData(6,"LAB_REQUEST_CONFLICT")]
    [InlineData(7,"LAB_REQUEST_IDEMPOTENCY_CONFLICT")]
    [InlineData(9,"DATABASE_ERROR")]
    public async Task ExpectedStatusesAreTypedResultsAndNeverCommitRejectedMutations(int status,string code)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(status,null);
        var (unit,factory,_)=Unit(fixture,token,false);
        var repo=new LabRequestTransitionRepository(fixture.ConnectionFactory,factory.Object,new RecordingLogger<LabRequestTransitionRepository>());
        (await repo.LoadAsync(42,Org,Request,"approve",token)).ShouldFail().Code.Should().Be(code);
        (await repo.TransitionAsync(42,Org,Request,Plan,"K-1",new byte[8],token)).ShouldFail().Code.Should().Be(code);
        unit.Verify(x=>x.RollbackAsync(token),Times.Once);
        unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task CorruptPrivateSnapshotFailsClosedWithoutMutation()
    {
        var token=TestContext.Current.CancellationToken;
        foreach(var payload in new[] { null,"null","{}","not json",
            Snapshot.Replace("9007199254740993","9007199254740994"),Snapshot.Replace("9007199254741011","9007199254741012"),
            Snapshot.Replace("createdByUserId\":21","createdByUserId\":0"),Snapshot.Replace("submittedByUserId\":22","submittedByUserId\":-1"),
            Snapshot.Replace("submittedByUserId\":22","submittedByUserId\":0"),
            Snapshot.Replace(",\"submittedByUserId\":22","",StringComparison.Ordinal),
            Snapshot.Replace("submitted\"","wrong\""),Snapshot.Replace("AABBCCDDEEFF0011","bad") })
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var units=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
            var logger = new RecordingLogger<LabRequestTransitionRepository>();
            var repo = new LabRequestTransitionRepository(fixture.ConnectionFactory, units.Object, logger);
            (await repo.LoadAsync(42,Org,Request,"approve",token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
            logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
            units.VerifyNoOtherCalls();
        }
    }

    [Fact]
    public async Task MalformedOrMismatchedReceiptCannotCommit()
    {
        var token=TestContext.Current.CancellationToken;
        foreach(var payload in new[] { null,"null",Receipt.Replace("9007199254740993","9007199254740994"),
            Receipt.Replace("9007199254741011","9007199254741012"),Receipt.Replace("approved","rejected"),Receipt.Replace("1122334455667788","bad") })
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var (unit,factory,_)=Unit(fixture,token,false);
            var repo=new LabRequestTransitionRepository(fixture.ConnectionFactory,factory.Object,new RecordingLogger<LabRequestTransitionRepository>());
            (await repo.TransitionAsync(42,Org,Request,Plan,"K-1",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
            unit.Verify(x=>x.RollbackAsync(token),Times.Once);
            unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    public async Task DeserializationFailureDisposesUncommittedUnitAndNeverLeaksException(string malformed)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,malformed);
        var (unit,factory,_)=Unit(fixture,token,false);
        var repository=new LabRequestTransitionRepository(fixture.ConnectionFactory,factory.Object,new RecordingLogger<LabRequestTransitionRepository>());
        (await repository.TransitionAsync(42,Org,Request,Plan,"K-1",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
        unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task InfrastructureFailureClassifiesButCallerCancellationPropagates()
    {
        var token=TestContext.Current.CancellationToken;
        var units=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        units.Setup(x=>x.Create()).Throws(new InvalidOperationException("fixture failure"));
        var logger=new RecordingLogger<LabRequestTransitionRepository>();
        var repository=new LabRequestTransitionRepository(new ThrowingConnectionFactory(),units.Object,logger);
        (await repository.LoadAsync(42,Org,Request,"approve",token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.TransitionAsync(42,Org,Request,Plan,"K-1",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(2);
        var cancelUnits=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        cancelUnits.Setup(x=>x.Create()).Throws(new OperationCanceledException());
        var cancelLogger=new RecordingLogger<LabRequestTransitionRepository>();
        var cancelled=new LabRequestTransitionRepository(new CancellingConnectionFactory(),cancelUnits.Object,cancelLogger);
        var load=()=>cancelled.LoadAsync(42,Org,Request,"approve",token);
        var save=()=>cancelled.TransitionAsync(42,Org,Request,Plan,"K-1",new byte[8],token);
        await load.Should().ThrowAsync<OperationCanceledException>();
        await save.Should().ThrowAsync<OperationCanceledException>();
        cancelLogger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task TransitionReplayAttachesOnlyValidEffectiveCorrelationAfterCommit()
    {
        var token = TestContext.Current.CancellationToken;
        const string valid = "0123456789abcdef0123456789abcdef";
        foreach (var persisted in new[] { valid, "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz" })
        {
            using var fixture = new LabRequestSqlFixture(0, Receipt);
            fixture.ReturnEffectiveCorrelation(persisted);
            var (unit, factory, _) = Unit(fixture, token, true);
            using var activity = new Activity("fixture-transition-replay").Start();
            unit.Setup(x => x.CommitAsync(token)).Callback(() => activity.GetTagItem("lab.audit.correlation").Should().BeNull()).Returns(Task.CompletedTask);
            var repository = new LabRequestTransitionRepository(fixture.ConnectionFactory, factory.Object, new RecordingLogger<LabRequestTransitionRepository>());
            (await repository.TransitionAsync(42, Org, Request, Plan, "K-1", new byte[8], token)).ShouldSucceed();
            activity.GetTagItem("lab.audit.correlation").Should().Be(persisted == valid ? valid : null);
            unit.Verify(x => x.CommitAsync(token), Times.Once);
        }
    }

    [Fact]
    public async Task TransitionReceiptWithoutRequiredTimestampDoesNotCommit()
    {
        var token = TestContext.Current.CancellationToken;
        var payload = Receipt.Replace(",\"transitionedAtUtc\":\"2026-12-26T00:00:00Z\"", "", StringComparison.Ordinal);
        payload.Should().NotBe(Receipt);
        using var fixture = new LabRequestSqlFixture(0, payload);
        var (unit, factory, _) = Unit(fixture, token, false);
        var logger = new RecordingLogger<LabRequestTransitionRepository>();
        var repository = new LabRequestTransitionRepository(fixture.ConnectionFactory, factory.Object, logger);
        (await repository.TransitionAsync(42, Org, Request, Plan, "K-1", new byte[8], token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        unit.Verify(x => x.DisposeAsync(), Times.Once);
        unit.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
    }

    private static (Mock<IUnitOfWork>,Mock<IUnitOfWorkFactory>,System.Data.Common.DbTransaction) Unit(
        LabRequestSqlFixture fixture,CancellationToken token,bool commit)
    {
        var transaction=new Mock<System.Data.Common.DbTransaction>().Object;
        var unit=new Mock<IUnitOfWork>(MockBehavior.Strict);
        unit.SetupGet(x=>x.Connection).Returns(fixture.Connection);
        unit.SetupGet(x=>x.Transaction).Returns(transaction);
        unit.Setup(x=>x.BeginTransactionAsync(token)).Returns(Task.CompletedTask);
        if(commit)unit.Setup(x=>x.CommitAsync(token)).Returns(Task.CompletedTask);
        else unit.Setup(x=>x.RollbackAsync(token)).Returns(Task.CompletedTask);
        unit.Setup(x=>x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        var factory=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        factory.Setup(x=>x.Create()).Returns(unit.Object);
        return (unit,factory,transaction);
    }
}
