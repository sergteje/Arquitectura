using System.Diagnostics;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Infrastructure.Persistence;
using Moq;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class LabRequestSubmissionRepositoryTests
{
    [Fact]
    public async Task InfrastructureFailureMapsToResultAndCancellationIsNotALoggedFailure()
    {
        var token=TestContext.Current.CancellationToken;
        var factory=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        var logger=new RecordingLogger<LabRequestSubmissionRepository>();
        factory.Setup(x=>x.Create()).Throws(new InvalidOperationException("Internal SQL connection fixture"));
        var repo=new LabRequestSubmissionRepository(factory.Object,logger);
        var result=await repo.SubmitAsync(1,2,3,"Key",new byte[8],token);
        var error=result.ShouldFail();
        error.Code.Should().Be("DATABASE_ERROR");
        error.Message.Should().NotContain("Internal SQL");
        logger.Entries.Should().ContainSingle();

        var cancellationFactory=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        cancellationFactory.Setup(x=>x.Create()).Throws(new OperationCanceledException());
        var cancellationLogger=new RecordingLogger<LabRequestSubmissionRepository>();
        var cancelled=new LabRequestSubmissionRepository(cancellationFactory.Object,cancellationLogger);
        var operation=()=>cancelled.SubmitAsync(1,2,3,"Key",new byte[8],token);
        await operation.Should().ThrowAsync<OperationCanceledException>();
        cancellationLogger.Entries.Should().BeEmpty();
    }
}

public sealed class LabRequestSubmissionTransactionContractTests
{
    private const long Org=9007199254740993L, Request=9007199254741001L;
    private const string Receipt="""
        {"organizationId":"9007199254740993","requestId":"9007199254741001","state":"submitted","version":"1122334455667788","submittedAtUtc":"2026-12-26T00:00:00Z"}
        """;

    [Fact]
    public async Task ValidReceiptCommitsExactlyTheTransactionPassedToDapper()
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,Receipt);
        fixture.ReturnPersistedInputCorrelation();
        var (unit,factory,transaction)=Unit(fixture,token,commit:true);
        var repository=new LabRequestSubmissionRepository(factory.Object,new RecordingLogger<LabRequestSubmissionRepository>());
        var version=Convert.FromHexString("AABBCCDDEEFF0011");
        using var activity=new Activity("fixture").SetIdFormat(ActivityIdFormat.W3C)
            .SetParentId("00-1234567890abcdef1234567890abcdef-1234567890abcdef-01").Start();
        var response=(await repository.SubmitAsync(42,Org,Request,"Key",version,token)).ShouldSucceed();
        fixture.Value("CorrelationId").Should().BeOfType<string>().Which.Should().MatchRegex("^[a-f0-9]{32}$")
            .And.NotBe(activity.TraceId.ToHexString()).And.Be(activity.GetTagItem("lab.audit.correlation") as string);
        response.RequestId.Should().Be(Request.ToString());
        fixture.AssertCommand("dbo.sp_LabRequest_Submit",Org,42);
        fixture.Value("IdempotencyKey").Should().Be("Key");
        fixture.Value("ExpectedVersion").Should().BeEquivalentTo(version);
        fixture.AssignedTransaction.Should().BeSameAs(transaction);
        unit.Verify(x=>x.BeginTransactionAsync(token),Times.Once);
        unit.Verify(x=>x.CommitAsync(token),Times.Once);
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
        unit.Verify(x=>x.RollbackAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Theory]
    [InlineData("1234567890abcdefabcdef1234567890")]
    [InlineData(null)]
    public async Task ReplayTagsOnlyEffectivePersistedCorrelationOrNoneForLegacyReceipt(string? committedCorrelation)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,Receipt);
        fixture.ReturnEffectiveCorrelation(committedCorrelation);
        var (unit,factory,_)=Unit(fixture,token,commit:true);
        using var activity=new Activity("fixture-replay").Start();
        var repository=new LabRequestSubmissionRepository(factory.Object,new RecordingLogger<LabRequestSubmissionRepository>());
        (await repository.SubmitAsync(42,Org,Request,"Key",new byte[8],token)).ShouldSucceed().RequestId.Should().Be(Request.ToString());
        fixture.Value("CorrelationId").Should().BeOfType<string>().Which.Should().NotBe(committedCorrelation);
        activity.GetTagItem("lab.audit.correlation").Should().Be(committedCorrelation);
        unit.Verify(x=>x.CommitAsync(token),Times.Once);
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"LAB_REQUEST_NOT_FOUND")]
    [InlineData(4,"LAB_REQUEST_INVALID")]
    [InlineData(6,"LAB_REQUEST_CONFLICT")]
    [InlineData(7,"LAB_REQUEST_IDEMPOTENCY_CONFLICT")]
    [InlineData(22,"LAB_REQUEST_SERIES_UNAVAILABLE")]
    [InlineData(9,"DATABASE_ERROR")]
    public async Task ExpectedRejectionsReturnFailureAndRollbackWithoutCommit(int status,string code)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(status,null);
        var (unit,factory,transaction)=Unit(fixture,token,commit:false);
        var logger = new RecordingLogger<LabRequestSubmissionRepository>();
        var repository = new LabRequestSubmissionRepository(factory.Object, logger);
        (await repository.SubmitAsync(42,Org,Request,"Key",new byte[8],token)).ShouldFail().Code.Should().Be(code);
        if (status == 9) logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
        else logger.Entries.Should().BeEmpty();
        fixture.AssignedTransaction.Should().BeSameAs(transaction);
        unit.Verify(x=>x.BeginTransactionAsync(token),Times.Once);
        unit.Verify(x=>x.RollbackAsync(token),Times.Once);
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
        unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    public async Task InvalidInfrastructureReceiptFailsClosedAndRollsBackBeforeCommit(string? payload)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,payload);
        var (unit,factory,_)=Unit(fixture,token,commit:false);
        var repository=new LabRequestSubmissionRepository(factory.Object,new RecordingLogger<LabRequestSubmissionRepository>());
        (await repository.SubmitAsync(42,Org,Request,"Key",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        unit.Verify(x=>x.BeginTransactionAsync(token),Times.Once);
        unit.Verify(x=>x.RollbackAsync(token),Times.Once);
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
        unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task WrongReceiptIdentityOrVersionCannotCommit()
    {
        var token=TestContext.Current.CancellationToken;
        foreach(var payload in new[] { Receipt.Replace("9007199254740993","9007199254740994"),
            Receipt.Replace("9007199254741001","9007199254741002"), Receipt.Replace("1122334455667788","wrong") })
        {
            using var fixture=new LabRequestSqlFixture(0,payload);
            var (unit,factory,_)=Unit(fixture,token,commit:false);
            var repository=new LabRequestSubmissionRepository(factory.Object,new RecordingLogger<LabRequestSubmissionRepository>());
            (await repository.SubmitAsync(42,Org,Request,"Key",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
            unit.Verify(x=>x.RollbackAsync(token),Times.Once);
            unit.Verify(x=>x.DisposeAsync(),Times.Once);
            unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    public async Task CorruptResponseProtocolCannotCommitAndDisposesTheUncommittedUnit(string payload)
    {
        var token=TestContext.Current.CancellationToken;
        using var fixture=new LabRequestSqlFixture(0,payload);
        var (unit,factory,_)=Unit(fixture,token,commit:false);
        var repository=new LabRequestSubmissionRepository(factory.Object,new RecordingLogger<LabRequestSubmissionRepository>());
        (await repository.SubmitAsync(42,Org,Request,"Key",new byte[8],token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        unit.Verify(x=>x.BeginTransactionAsync(token),Times.Once);
        unit.Verify(x=>x.DisposeAsync(),Times.Once);
        unit.Verify(x=>x.CommitAsync(It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task MalformedPersistedCorrelationIsNotAttachedEvenAfterSuccessfulReplay()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var invalid in new[] { "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz", "12345678-90ab-cdef-abcd-ef1234567890" })
        {
            using var fixture = new LabRequestSqlFixture(0, Receipt);
            fixture.ReturnEffectiveCorrelation(invalid);
            var (unit, factory, _) = Unit(fixture, token, commit: true);
            using var activity = new Activity("fixture-replay-invalid").Start();
            unit.Setup(x => x.CommitAsync(token)).Callback(() => activity.GetTagItem("lab.audit.correlation").Should().BeNull()).Returns(Task.CompletedTask);
            var repository = new LabRequestSubmissionRepository(factory.Object, new RecordingLogger<LabRequestSubmissionRepository>());
            (await repository.SubmitAsync(42, Org, Request, "Key", new byte[8], token)).ShouldSucceed();
            activity.GetTagItem("lab.audit.correlation").Should().BeNull();
            unit.Verify(x => x.CommitAsync(token), Times.Once);
        }
    }

    [Fact]
    public async Task ReceiptWithoutRequiredSubmissionTimestampDoesNotCommit()
    {
        var token = TestContext.Current.CancellationToken;
        var payload = Receipt.Replace(",\"submittedAtUtc\":\"2026-12-26T00:00:00Z\"", "", StringComparison.Ordinal);
        payload.Should().NotBe(Receipt);
        using var fixture = new LabRequestSqlFixture(0, payload);
        var (unit, factory, _) = Unit(fixture, token, commit: false);
        var logger = new RecordingLogger<LabRequestSubmissionRepository>();
        var repository = new LabRequestSubmissionRepository(factory.Object, logger);
        (await repository.SubmitAsync(42, Org, Request, "Key", new byte[8], token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        unit.Verify(x => x.DisposeAsync(), Times.Once);
        unit.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        logger.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Error);
    }

    private static (Mock<IUnitOfWork> Unit,Mock<IUnitOfWorkFactory> Factory,System.Data.Common.DbTransaction Transaction)
        Unit(LabRequestSqlFixture fixture,CancellationToken token,bool commit)
    {
        var transaction=new Mock<System.Data.Common.DbTransaction>().Object;
        var unit=new Mock<IUnitOfWork>(MockBehavior.Strict);
        unit.SetupGet(x=>x.Connection).Returns(fixture.Connection);
        unit.SetupGet(x=>x.Transaction).Returns(transaction);
        unit.Setup(x=>x.BeginTransactionAsync(token)).Returns(Task.CompletedTask);
        unit.Setup(x=>x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        if(commit)
            unit.Setup(x=>x.CommitAsync(token)).Returns(Task.CompletedTask);
        else
            unit.Setup(x=>x.RollbackAsync(token)).Returns(Task.CompletedTask);
        var factory=new Mock<IUnitOfWorkFactory>(MockBehavior.Strict);
        factory.Setup(x=>x.Create()).Returns(unit.Object);
        return(unit,factory,transaction);
    }
}
