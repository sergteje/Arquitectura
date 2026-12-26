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

public sealed class LabRequestTraceTests
{
    [Fact]
    public async Task AuthenticatedCommandsUseExactVersionsAndTypedFailures()
    {
        var token=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();current.SetupGet(x=>x.IsAuthenticated).Returns(true);current.SetupGet(x=>x.UserId).Returns(42);
        var repo=new Mock<ILabRequestTraceRepository>(MockBehavior.Strict);
        const string version="AABBCCDDEEFF0011";
        var value=new LabRequestTraceDto(version,true,true,[],[],[]);
        var id=Guid.NewGuid();
        repo.Setup(x=>x.ExecuteAsync(42,2,3,"read",null,null,null,null,null,token)).ReturnsAsync(Result<LabRequestTraceDto>.Success(value));
        repo.Setup(x=>x.ExecuteAsync(42,2,3,"link",4,"related",It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),null,token)).ReturnsAsync(Result<LabRequestTraceDto>.Success(value));
        repo.Setup(x=>x.ExecuteAsync(42,2,3,"attach",null,null,It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),null,id,token)).ReturnsAsync(Result<LabRequestTraceDto>.Success(value));
        var service=new LabRequestTraceService(current.Object,repo.Object);
        var get=new GetLabRequestTraceHandler(service);var link=new LinkLabRequestHandler(service);var attach=new AttachLabRequestHandler(service);
        (await get.Handle(new(2,3),token)).ShouldSucceed();
        (await link.Handle(new(2,3,4,new("related",version,version)),token)).ShouldSucceed();
        (await attach.Handle(new(2,3,id,new(version)),token)).ShouldSucceed();
        (await get.Handle(new(0,3),token)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await link.Handle(new(2,3,3,new("related",version,version)),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        (await attach.Handle(new(2,3,Guid.Empty,new(version)),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_INVALID");
        current.SetupGet(x=>x.IsAuthenticated).Returns(false);
        (await get.Handle(new(2,3),token)).ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        repo.VerifyAll();
    }
}
