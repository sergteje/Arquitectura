using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationSettingsTests
{
    [Fact]
    public async Task InvalidActorScopeBranchAndVersionNeverReachRepository()
    {
        var token=TestContext.Current.CancellationToken;
        var actor=new Mock<ICurrentUser>(); var authenticated=false;
        actor.SetupGet(x=>x.IsAuthenticated).Returns(()=>authenticated);
        actor.SetupGet(x=>x.UserId).Returns(42);
        var repository=new Mock<IOrganizationSettingsRepository>(MockBehavior.Strict);
        var service=new OrganizationSettingsService(actor.Object,repository.Object);
        (await service.ReadAsync(new(10,null),token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        authenticated=true;
        (await service.ReadAsync(new(0,null),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await service.ReadAsync(new(10,"01"),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,null,new("bad",false,20)),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,"11",new("0000000000000000",false,101)),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        (await service.WriteAsync(new(10,null,null!),token)).ShouldFail().Code.Should().Be("ORGANIZATION_SETTINGS_INVALID");
        repository.VerifyNoOtherCalls();
    }
}
