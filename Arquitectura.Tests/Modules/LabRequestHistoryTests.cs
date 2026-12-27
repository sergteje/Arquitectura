using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestHistoryTests
{
    [Fact]
    public async Task CurrentActorAndBoundedPageArePassedToTheScopedHistoryRepository()
    {
        var token=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        var repo=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var page=new LabRequestHistoryPage([new("submitted","draft","submitted",DateTimeOffset.UtcNow)],1,1,50);
        repo.Setup(x=>x.GetHistoryAsync(42,2,3,1,50,token)).ReturnsAsync(Result<LabRequestHistoryPage>.Success(page));
        var lastPage=new LabRequestHistoryPage([],0,LabRequestRules.MaximumPage,1);
        repo.Setup(x=>x.GetHistoryAsync(42,2,3,LabRequestRules.MaximumPage,1,token))
            .ReturnsAsync(Result<LabRequestHistoryPage>.Success(lastPage));
        var handler=new GetLabRequestHistoryHandler(new LabRequestService(current.Object,repo.Object));
        (await handler.Handle(new(2,3,1,50),token)).ShouldSucceed().Should().BeSameAs(page);
        (await handler.Handle(new(2,3,LabRequestRules.MaximumPage,1),token)).ShouldSucceed().Should().BeSameAs(lastPage);
        repo.VerifyAll();
        foreach(var query in new GetLabRequestHistoryQuery[]{new(0,3,1,20),new(2,0,1,20),new(2,3,0,20),new(2,3,1,51)})
            (await handler.Handle(query,token)).ShouldFail().Error.Code.Should().Be(query.OrganizationId==0?"ORGANIZATION_SCOPE_REQUIRED":"LAB_REQUEST_INVALID");
        current.SetupGet(x=>x.IsAuthenticated).Returns(false);
        (await handler.Handle(new(2,3,1,20),token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
    }
    [Fact]
    public async Task AuditHandlerRejectsInvalidScopeFiltersAndUnauthenticatedActorInTheService()
    {
        var token=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        var repo=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var valid=new ListLabRequestAuditQuery(2,null,null,null,1,20);
        var page=new LabRequestAuditPage([],0,1,20);
        repo.Setup(x=>x.ListAuditAsync(42,valid,token)).ReturnsAsync(Result<LabRequestAuditPage>.Success(page));
        var handler=new ListLabRequestAuditHandler(new LabRequestService(current.Object,repo.Object));
        (await handler.Handle(valid,token)).ShouldSucceed().Should().BeSameAs(page);
        foreach(var query in new[]{valid with {Page=0},valid with {PageSize=51},valid with {ActorUserId=0},valid with {RequestId=0},valid with {Action="unknown"}})
            (await handler.Handle(query,token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        (await handler.Handle(valid with {OrganizationId=0},token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        current.SetupGet(x=>x.IsAuthenticated).Returns(false);
        (await handler.Handle(valid,token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        repo.VerifyAll();
    }

    [Fact]
    public void HistoryAndAuditValidatorsEnforceBoundsAndOptionalFilterContracts()
    {
        var history=new GetLabRequestHistoryValidator();
        var validHistory=new GetLabRequestHistoryQuery(2,3,LabRequestRules.MaximumPage,1);
        history.TestValidate(validHistory).IsValid.Should().BeTrue();
        history.TestValidate(validHistory with {PageSize=LabRequestRules.MaximumHistoryPageSize}).IsValid.Should().BeTrue();
        history.TestValidate(validHistory with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        history.TestValidate(validHistory with {Page=0}).ShouldHaveValidationErrorFor(x=>x.Page);
        history.TestValidate(validHistory with {Page=LabRequestRules.MaximumPage+1}).ShouldHaveValidationErrorFor(x=>x.Page);
        history.TestValidate(validHistory with {PageSize=0}).ShouldHaveValidationErrorFor(x=>x.PageSize);
        history.TestValidate(validHistory with {PageSize=LabRequestRules.MaximumHistoryPageSize+1}).ShouldHaveValidationErrorFor(x=>x.PageSize);

        var audit=new ListLabRequestAuditValidator();
        var noFilters=new ListLabRequestAuditQuery(2,null,null,null,LabRequestRules.MaximumPage,1);
        var filtered=noFilters with {RequestId=1,ActorUserId=1,Action="executed",PageSize=LabRequestRules.MaximumHistoryPageSize};
        foreach (var valid in new[] {noFilters,filtered})
        {
            LabRequestAuditRules.IsValid(valid).Should().BeTrue();
            audit.TestValidate(valid).IsValid.Should().BeTrue();
        }
        audit.TestValidate(noFilters with {Page=0}).ShouldHaveValidationErrorFor(x=>x.Page);
        audit.TestValidate(noFilters with {Page=LabRequestRules.MaximumPage+1}).ShouldHaveValidationErrorFor(x=>x.Page);
        audit.TestValidate(noFilters with {PageSize=0}).ShouldHaveValidationErrorFor(x=>x.PageSize);
        audit.TestValidate(noFilters with {PageSize=LabRequestRules.MaximumHistoryPageSize+1}).ShouldHaveValidationErrorFor(x=>x.PageSize);
        audit.TestValidate(noFilters with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        audit.TestValidate(noFilters with {ActorUserId=0}).ShouldHaveValidationErrorFor(x=>x.ActorUserId);
        audit.TestValidate(noFilters with {Action="unknown"}).ShouldHaveValidationErrorFor(x=>x.Action);
    }
}
