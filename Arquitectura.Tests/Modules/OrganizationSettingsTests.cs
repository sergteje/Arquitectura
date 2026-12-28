using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationSettingsTests
{
    [Fact]
    public async Task InvalidActorScopeBranchAndVersionNeverReachRepository()
    {
        var token=TestContext.Current.CancellationToken;
        var actor=new Mock<ICurrentUser>(); var authenticated=false; int? userId=42;
        actor.SetupGet(x=>x.IsAuthenticated).Returns(()=>authenticated);
        actor.SetupGet(x=>x.UserId).Returns(()=>userId);
        var repository=new Mock<IOrganizationSettingsRepository>(MockBehavior.Strict);
        var service=new OrganizationSettingsService(actor.Object,repository.Object);
        (await service.ReadAsync(new(10,null),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        authenticated=true;
        userId=0;
        (await service.ReadAsync(new(10,null),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        userId=42;
        (await service.ReadAsync(new(0,null),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.ReadAsync(new(10,"01"),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.ReadAsync(new(10,"0"),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,null,new("bad",false,20)),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,"11",new("0000000000000000",false,101)),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,"11",new("0000000000000000",false,9)),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,null,null!),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("9007199254740993", 9007199254740993L, false, 10)]
    [InlineData("9223372036854775807", 9223372036854775807L, true, 100)]
    public async Task ValidReadAndWritePreserveScopeNullableSettingsAndVersion(
        string? branchId, long? parsedBranchId, bool? importEnabled, int? defaultPageSize)
    {
        const long organizationId = 9007199254740995L;
        const string version = "0123456789ABCDEF";
        byte[] expectedVersion = [1, 35, 69, 103, 137, 171, 205, 239];
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationSettingsRepository>(MockBehavior.Strict);
        var dto = new OrganizationSettingsDto(branchId, version, importEnabled, defaultPageSize, true, 50);
        repository.Setup(x => x.ReadAsync(organizationId, 42, parsedBranchId, token))
            .ReturnsAsync(Result<OrganizationSettingsDto>.Success(dto));
        repository.Setup(x => x.WriteAsync(organizationId, 42, parsedBranchId,
                It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), importEnabled, defaultPageSize, token))
            .ReturnsAsync(Result<OrganizationSettingsDto>.Success(dto));
        var service = new OrganizationSettingsService(actor.Object, repository.Object);

        (await new GetOrganizationSettingsHandler(service).Handle(new(organizationId, branchId), token))
            .ShouldSucceed().Should().Be(dto);
        (await new SetOrganizationSettingsHandler(service).Handle(
                new(organizationId, branchId, new(version, importEnabled, defaultPageSize)), token))
            .ShouldSucceed().Should().Be(dto);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
