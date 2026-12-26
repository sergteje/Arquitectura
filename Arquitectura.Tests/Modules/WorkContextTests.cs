using FluentAssertions;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class WorkContextTests
{
    [Theory]
    [InlineData("branch", null)]
    [InlineData("center", "01")]
    [InlineData("center", "9223372036854775808")]
    [InlineData("grant", "1")]
    [InlineData("unknown", "1")]
    public void InvalidCommandsRemainResults(string action, string? branch)
    {
        var result = WorkContext.Parse(new(action, BranchId: branch));
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void CanonicalBigIntAndFiscalDatesArePreserved()
    {
        var result = WorkContext.Parse(new("center", "Centre", BranchId:"9007199254740993"));
        result.IsSuccess.Should().BeTrue();
        result.ShouldSucceed().BranchId.Should().Be(9007199254740993L);
        WorkContext.Parse(new("year","2027",StartsOn:new DateOnly(2027,12,31),EndsOn:new DateOnly(2027,1,1)))
            .IsFailure.Should().BeTrue();
        WorkContext.Parse(new("period","January",FiscalYearId:"1",StartsOn:new DateOnly(2027,1,1),EndsOn:new DateOnly(2027,1,31)))
            .IsSuccess.Should().BeTrue();
        WorkContext.Parse(new("assign",BranchId:"1",WorkCenterId:"2",FiscalYearId:"3",PeriodId:"4",RequestId:"5",
            DocumentDate:new DateOnly(2027,1,12),ExpectedVersion:"0000000000000001")).IsSuccess.Should().BeTrue();
    }
    [Fact]
    public async Task SynchronousValidationKeepsPrecedenceOverCancellationAndPersistenceReceivesCallerToken()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        caller.Cancel();
        var actor = new Mock<ICurrentUser>();
        var repository = new Mock<IWorkContextRepository>(MockBehavior.Strict);
        var service = new WorkContext(actor.Object, repository.Object);
        (await service.MutateAsync(0, new("read"), caller.Token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        (await service.ReadAsync(0, caller.Token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        (await service.ReadAsync(0, caller.Token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.MutateAsync(1, new("close", PeriodId: "1"), caller.Token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        repository.VerifyNoOtherCalls();

        repository.Setup(x => x.ExecuteAsync(1, 42, It.IsAny<WorkContextOperation>(), caller.Token))
            .ThrowsAsync(new OperationCanceledException(caller.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ReadAsync(1, caller.Token));
        repository.Verify(x => x.ExecuteAsync(1, 42, It.IsAny<WorkContextOperation>(), caller.Token), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CurrentActorAndCommandsUseTypedValidationBeforePersistence()
    {
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        var repository = new Mock<IWorkContextRepository>(MockBehavior.Strict);
        var service = new WorkContext(actor.Object, repository.Object);
        (await service.ReadAsync(1, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        (await service.ReadAsync(0, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.MutateAsync(1, new("read"),token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        (await service.MutateAsync(1, new("close",PeriodId:"1"),token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        repository.Setup(x=>x.ExecuteAsync(1,42,It.IsAny<WorkContextOperation>(),token))
            .ReturnsAsync(Result<WorkContextDto>.Success(new([],[],[],[],[],[])));
        (await new ReadWorkContextHandler(service).Handle(new(1),token)).ShouldSucceed().Branches.Should().BeEmpty();
        (await new MutateWorkContextHandler(service).Handle(new(1,new("branch","Example")),token)).ShouldSucceed().Branches.Should().BeEmpty();
        WorkContext.Parse(new("close",FiscalYearId:"1",PeriodId:"2")).ShouldSucceed();
        WorkContext.Parse(new("grant",BranchId:"1",TargetUserId:10)).ShouldSucceed();
        repository.VerifyAll();
    }
}
