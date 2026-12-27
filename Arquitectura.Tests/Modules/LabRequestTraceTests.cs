using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Modules.LabRequests.Errors;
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

    [Fact]
    public async Task InvalidActorAndIdentityNeverReachTheRepository()
    {
        var token=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        var repo=new Mock<ILabRequestTraceRepository>(MockBehavior.Strict);
        var service=new LabRequestTraceService(current.Object,repo.Object);
        foreach (var actor in new int?[] { null,0,-1 })
        {
            current.SetupGet(x=>x.UserId).Returns(actor);
            (await service.Read(new(2,3),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        }
        current.SetupGet(x=>x.UserId).Returns(42);
        const string version="AABBCCDDEEFF0011";
        (await service.Read(new(2,0),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.Link(new(2,3,0,new("related",version,version)),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.Link(new(2,3,4,null!),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        foreach(var kind in new string?[] { null,"","RELATED" })
            (await service.Link(new(2,3,4,new(kind,version,version)),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.Link(new(2,3,4,new("related",version,"AABBCCDDEEFF001G")),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.Attach(new(2,3,Guid.NewGuid(),null!),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        (await service.Attach(new(2,3,Guid.NewGuid(),new("AABBCCDDEEFF001G")),token)).ShouldFail().Code.Should().Be("LAB_REQUEST_INVALID");
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AllLinkKindsPreserveExactVersionPairAndTypedRepositoryConflict()
    {
        var token=TestContext.Current.CancellationToken;
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        var repo=new Mock<ILabRequestTraceRepository>(MockBehavior.Strict);
        var service=new LabRequestTraceService(current.Object,repo.Object);
        const string version="aabbccddeeff0011",otherVersion="2233445566778899";
        const long org=9007199254740993L,id=9007199254741011L,otherId=9007199254741051L;
        var value=new LabRequestTraceDto(version,true,true,[],[],[]);
        foreach (var kind in new[] {"related","predecessor","replacement"})
        {
            repo.Setup(x=>x.ExecuteAsync(42,org,id,"link",otherId,kind,
                It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),
                It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(otherVersion))),null,token))
                .ReturnsAsync(Result<LabRequestTraceDto>.Success(value));
            (await new LinkLabRequestHandler(service).Handle(new(org,id,otherId,new(kind,version,otherVersion)),token))
                .ShouldSucceed().Should().BeSameAs(value);
        }
        var documentId=Guid.NewGuid();
        repo.Setup(x=>x.ExecuteAsync(42,org,id,"attach",null,null,
            It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(version))),null,documentId,token))
            .ReturnsAsync(Result<LabRequestTraceDto>.Failure(LabRequestErrors.Conflict()));
        (await new AttachLabRequestHandler(service).Handle(new(org,id,documentId,new(version)),token))
            .ShouldFail().Error.Code.Should().Be("LAB_REQUEST_CONFLICT");
        repo.VerifyAll();
    }

    [Fact]
    public void TraceValidatorsEnforceFieldSpecificIdentityKindVersionAndDocumentRules()
    {
        const string version="aabbccddeeff0011",otherVersion="2233445566778899";
        var get=new GetLabRequestTraceValidator();
        get.TestValidate(new GetLabRequestTraceQuery(2,1)).IsValid.Should().BeTrue();
        get.TestValidate(new GetLabRequestTraceQuery(2,0)).ShouldHaveValidationErrorFor(x=>x.RequestId);
        var link=new LinkLabRequestValidator();
        var valid=new LinkLabRequestCommand(2,1,3,new("related",version,otherVersion));
        foreach (var kind in new[] {"related","predecessor","replacement"})
            link.TestValidate(valid with {Body=valid.Body with {Kind=kind}}).IsValid.Should().BeTrue();
        link.TestValidate(valid with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        link.TestValidate(valid with {OtherId=0}).ShouldHaveValidationErrorFor(x=>x.OtherId);
        link.TestValidate(valid with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        foreach(var kind in new[] {"","RELATED","unrelated"})
            link.TestValidate(valid with {Body=valid.Body with {Kind=kind}}).ShouldHaveValidationErrorFor(x=>x.Body.Kind);
        link.TestValidate(valid with {Body=valid.Body with {Version="AABBCCDDEEFF001G"}}).ShouldHaveValidationErrorFor(x=>x.Body.Version);
        link.TestValidate(valid with {Body=valid.Body with {OtherVersion="AABBCCDDEEFF001G"}}).ShouldHaveValidationErrorFor(x=>x.Body.OtherVersion);
        var attach=new AttachLabRequestValidator();
        var document=new AttachLabRequestCommand(2,1,Guid.NewGuid(),new(version));
        attach.TestValidate(document).IsValid.Should().BeTrue();
        attach.TestValidate(document with {RequestId=0}).ShouldHaveValidationErrorFor(x=>x.RequestId);
        attach.TestValidate(document with {DocumentId=Guid.Empty}).ShouldHaveValidationErrorFor(x=>x.DocumentId);
        attach.TestValidate(document with {Body=null!}).ShouldHaveValidationErrorFor(x=>x.Body);
        attach.TestValidate(document with {Body=new("AABBCCDDEEFF001G")}).ShouldHaveValidationErrorFor(x=>x.Body.Version);
    }
}
