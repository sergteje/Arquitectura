using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationRbacMediatorBoundaryTests
{
    [Fact]
    public async Task ConcreteGeneratedDispatchCannotBypassActorScopeOrGrantValidation()
    {
        const long org = 9007199254740993L;
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(false);
        actor.SetupGet(x => x.UserId).Returns(42);
        var rbac = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var membership = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = CreateFactory(root, actor.Object, rbac.Object, membership.Object);
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        // The application adapter uses Send<TResponse>. The source-generated concrete-type
        // overload must be equally unable to bypass the current signed actor or scope rules.
        (await mediator.Send<ListOrganizationPermissionsQuery, Result<List<OrganizationPermissionDto>, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<ListOrganizationRolesQuery, Result<List<OrganizationRoleDto>, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<ListOrganizationMembersQuery, Result<List<OrganizationMemberDto>, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<SetOrganizationRoleCommand, Result<OrganizationRoleRefDto, RequestError>>(new(org, null, new("Role", [ReadRequests])), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<SetOrganizationMemberCommand, Result<bool, RequestError>>(new(org, 43, new(true, ["1"])), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<ListMyOrganizationsQuery, Result<List<OrganizationMembershipDto>, RequestError>>(new(), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<ResolveOrganizationContextQuery, Result<OrganizationContextDto, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");

        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        (await mediator.Send<ListOrganizationPermissionsQuery, Result<List<OrganizationPermissionDto>, RequestError>>(new(0), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await mediator.Send<ListOrganizationRolesQuery, Result<List<OrganizationRoleDto>, RequestError>>(new(-1), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await mediator.Send<ListOrganizationMembersQuery, Result<List<OrganizationMemberDto>, RequestError>>(new(0), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await mediator.Send<SetOrganizationRoleCommand, Result<OrganizationRoleRefDto, RequestError>>(
            new(org, null, new("Role", ["organizations.*"])), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        (await mediator.Send<SetOrganizationMemberCommand, Result<bool, RequestError>>(
            new(org, 43, new(true, ["01"])), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        (await mediator.Send<ResolveOrganizationContextQuery, Result<OrganizationContextDto, RequestError>>(new(null), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        rbac.VerifyNoOtherCalls();
        membership.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ConcreteGeneratedDispatchPreservesSignedActorAndAuthoritativeRepositoryDenials()
    {
        const long org = 9007199254740993L;
        const string role = "9223372036854775807";
        var token = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var rbac = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var membership = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        rbac.Setup(x => x.PermissionsAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success([new(ReadRequests)]));
        rbac.Setup(x => x.RolesAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationRoleDto>>.Failure(OrganizationErrors.Forbidden()));
        rbac.Setup(x => x.MembersAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationMemberDto>>.Failure(OrganizationErrors.Forbidden()));
        rbac.Setup(x => x.SetRoleAsync(org, 42, long.MaxValue, "Elevated",
                It.Is<List<string?>>(codes => codes.SequenceEqual(new[] { ManageRoles })), token))
            .ReturnsAsync(Result<OrganizationRoleRefDto>.Failure(OrganizationErrors.Forbidden()));
        rbac.Setup(x => x.SetMemberAsync(org, 42, 43, true,
                It.Is<List<string?>>(ids => ids.SequenceEqual(new[] { role })), token))
            .ReturnsAsync(Result<bool>.Failure(OrganizationErrors.RbacTargetNotFound()));
        membership.Setup(x => x.ListAsync(42, token))
            .ReturnsAsync(Result<List<OrganizationMembershipDto>>.Success([new(org.ToString(), "Fixture")]));
        membership.Setup(x => x.HasMembershipAsync(42, org, token))
            .ReturnsAsync(Result<bool>.Success(true));
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = CreateFactory(root, actor.Object, rbac.Object, membership.Object);
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        (await mediator.Send<ListOrganizationPermissionsQuery, Result<List<OrganizationPermissionDto>, RequestError>>(new(org), token))
            .ShouldSucceed().Single().Code.Should().Be(ReadRequests);
        (await mediator.Send<ListOrganizationRolesQuery, Result<List<OrganizationRoleDto>, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<ListOrganizationMembersQuery, Result<List<OrganizationMemberDto>, RequestError>>(new(org), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<SetOrganizationRoleCommand, Result<OrganizationRoleRefDto, RequestError>>(
            new(org, role, new("Elevated", [ManageRoles])), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<SetOrganizationMemberCommand, Result<bool, RequestError>>(
            new(org, 43, new(true, [role])), token))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_RBAC_TARGET_NOT_FOUND");
        (await mediator.Send<ListMyOrganizationsQuery, Result<List<OrganizationMembershipDto>, RequestError>>(new(), token))
            .ShouldSucceed().Single().OrganizationId.Should().Be(org.ToString());
        (await mediator.Send<ResolveOrganizationContextQuery, Result<OrganizationContextDto, RequestError>>(new(org), token))
            .ShouldSucceed().OrganizationId.Should().Be(org.ToString());
        rbac.VerifyAll();
        membership.VerifyAll();
    }

    private static WebApplicationFactory<global::Program> CreateFactory(
        WebApplicationFactory<global::Program> root, ICurrentUser actor,
        IOrganizationRbacRepository rbac, IOrganizationRepository membership) =>
        root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrentUser>();
                services.RemoveAll<IOrganizationRbacRepository>();
                services.RemoveAll<IOrganizationRepository>();
                services.AddScoped(_ => actor);
                services.AddScoped(_ => rbac);
                services.AddScoped(_ => membership);
            });
        });
}
