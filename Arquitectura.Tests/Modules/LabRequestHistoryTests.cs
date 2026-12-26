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
        var handler=new GetLabRequestHistoryHandler(new LabRequestService(current.Object,repo.Object));
        (await handler.Handle(new(2,3,1,50),token)).ShouldSucceed().Should().BeSameAs(page);
        repo.VerifyAll();
        foreach(var query in new GetLabRequestHistoryQuery[]{new(0,3,1,20),new(2,0,1,20),new(2,3,0,20),new(2,3,1,51)})
            (await handler.Handle(query,token)).ShouldFail().Error.Code.Should().Be(query.OrganizationId==0?"ORGANIZATION_SCOPE_REQUIRED":"LAB_REQUEST_INVALID");
        current.SetupGet(x=>x.IsAuthenticated).Returns(false);
        (await handler.Handle(new(2,3,1,20),token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
    }
}
