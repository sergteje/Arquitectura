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
    public void NamesAndScopeIdsRequireCanonicalPositiveValuesAtTheirBoundaries()
    {
        foreach (var invalid in new WorkContextMutation[]
        {
            new("branch", ""),
            new("branch", "   "),
            new("branch", new string('x', 101)),
            new("center", "Centre", BranchId: "0"),
            new("center", "Centre", BranchId: "01"),
            new("center", "Centre", BranchId: "+1"),
            new("center", "Centre", BranchId: "1 "),
            new("center", "Centre", BranchId: "9223372036854775808"),
            new("center", "Centre"),
            new("center", "", BranchId: "1")
        })
            WorkContext.Parse(invalid).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");

        var maximumName = new string('x', 100);
        var branch = WorkContext.Parse(new("branch", $" {maximumName} ")).ShouldSucceed();
        branch.Action.Should().Be("branch");
        branch.Name.Should().Be(maximumName);
        var center = WorkContext.Parse(new("center", " Centre ", BranchId: "9223372036854775807")).ShouldSucceed();
        center.Action.Should().Be("center");
        center.Name.Should().Be("Centre");
        center.BranchId.Should().Be(long.MaxValue);
    }

    [Fact]
    public void FiscalAndPermissionActionsRequireTheirSpecificDatesAndIdentifiers()
    {
        var day = new DateOnly(2027, 1, 1);
        var year = WorkContext.Parse(new("year", "FY", StartsOn: day, EndsOn: day)).ShouldSucceed();
        year.Action.Should().Be("year");
        year.StartsOn.Should().Be(day);
        year.EndsOn.Should().Be(day);

        var period = WorkContext.Parse(new("period", "Day", FiscalYearId: "3", StartsOn: day, EndsOn: day)).ShouldSucceed();
        period.Action.Should().Be("period");
        period.FiscalYearId.Should().Be(3L);
        period.StartsOn.Should().Be(day);
        period.EndsOn.Should().Be(day);

        var reopen = WorkContext.Parse(new("reopen", FiscalYearId: "3", PeriodId: "4")).ShouldSucceed();
        reopen.Action.Should().Be("reopen");
        reopen.FiscalYearId.Should().Be(3L);
        reopen.PeriodId.Should().Be(4L);

        var revoke = WorkContext.Parse(new("revoke", BranchId: "1", TargetUserId: 42)).ShouldSucceed();
        revoke.Action.Should().Be("revoke");
        revoke.BranchId.Should().Be(1L);
        revoke.TargetUserId.Should().Be(42);

        foreach (var invalid in new WorkContextMutation[]
        {
            new("year", "FY", StartsOn: day),
            new("year", "FY", EndsOn: day),
            new("period", "Day", StartsOn: day, EndsOn: day),
            new("period", "Day", FiscalYearId: "3", StartsOn: day),
            new("period", "", FiscalYearId: "3", StartsOn: day, EndsOn: day),
            new("reopen", FiscalYearId: "3"),
            new("reopen", PeriodId: "4"),
            new("grant", BranchId: "1", TargetUserId: 0),
            new("revoke", BranchId: "1", TargetUserId: 0),
            new("revoke", TargetUserId: 42)
        })
            WorkContext.Parse(invalid).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
    }

    [Fact]
    public void AssignmentRequiresEveryCoordinateDateAndExactHexVersion()
    {
        var day = new DateOnly(2027, 1, 12);
        var mutation = new WorkContextMutation("assign", BranchId: "9007199254740993",
            WorkCenterId: "2", FiscalYearId: "3", PeriodId: "4", RequestId: "5",
            DocumentDate: day, ExpectedVersion: "00000000000000aF");
        var operation = WorkContext.Parse(mutation).ShouldSucceed();
        operation.Action.Should().Be("assign");
        operation.BranchId.Should().Be(9007199254740993L);
        operation.WorkCenterId.Should().Be(2L);
        operation.FiscalYearId.Should().Be(3L);
        operation.PeriodId.Should().Be(4L);
        operation.RequestId.Should().Be(5L);
        operation.DocumentDate.Should().Be(day);
        operation.ExpectedVersion.Should().Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0xAF });

        foreach (var invalid in new[]
        {
            mutation with { BranchId = null },
            mutation with { WorkCenterId = null },
            mutation with { FiscalYearId = null },
            mutation with { PeriodId = null },
            mutation with { RequestId = null },
            mutation with { DocumentDate = null },
            mutation with { ExpectedVersion = null },
            mutation with { ExpectedVersion = "000000000000000G" },
            mutation with { ExpectedVersion = "0001" }
        })
            WorkContext.Parse(invalid).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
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
        actor.SetupGet(x => x.UserId).Returns(0);
        (await service.ReadAsync(1, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        actor.SetupGet(x => x.UserId).Returns(42);
        (await service.ReadAsync(0, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.MutateAsync(1, new("read"),token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        (await service.MutateAsync(1, new("close",PeriodId:"1"),token)).ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        (await service.MutateAsync(1, new("assign", WorkCenterId: "2", FiscalYearId: "3", PeriodId: "4", RequestId: "5",
            DocumentDate: new DateOnly(2027, 1, 12), ExpectedVersion: "0000000000000001"), token))
            .ShouldFail().Code.Should().Be("WORK_CONTEXT_INVALID");
        repository.VerifyNoOtherCalls();
        repository.Setup(x=>x.ExecuteAsync(1,42,It.IsAny<WorkContextOperation>(),token))
            .ReturnsAsync(Result<WorkContextDto>.Success(new([],[],[],[],[],[])));
        (await new ReadWorkContextHandler(service).Handle(new(1),token)).ShouldSucceed().Branches.Should().BeEmpty();
        (await new MutateWorkContextHandler(service).Handle(new(1,new("branch","Example")),token)).ShouldSucceed().Branches.Should().BeEmpty();
        WorkContext.Parse(new("close",FiscalYearId:"1",PeriodId:"2")).ShouldSucceed();
        WorkContext.Parse(new("grant",BranchId:"1",TargetUserId:10)).ShouldSucceed();
        repository.VerifyAll();
    }
}
