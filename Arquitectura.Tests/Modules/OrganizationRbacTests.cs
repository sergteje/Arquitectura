using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationRbacTests
{
    private static ICurrentUser Actor(bool authenticated, int? id)
    {
        var mock = new Mock<ICurrentUser>();
        mock.SetupGet(x => x.IsAuthenticated).Returns(authenticated);
        mock.SetupGet(x => x.UserId).Returns(id);
        return mock.Object;
    }

    [Theory]
    [InlineData(false, 42)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    public async Task CurrentActorIsMandatory(bool authenticated, int? id)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var rbac = new OrganizationRbac(Actor(authenticated, id), repository.Object);
        (await rbac.PermissionsAsync(1, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await rbac.RequireAsync(1, ManageRoles, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(ManageRoles)]
    [InlineData(ManageMembers)]
    [InlineData(ReadRequests)]
    [InlineData(ReadOwnRequests)]
    [InlineData(ReadRequestNotes)]
    [InlineData(ManageRequestCustomFields)]
    [InlineData(WriteRequests)]
    [InlineData(ApproveRequests)]
    [InlineData(ExecuteRequests)]
    [InlineData(ReadDocuments)]
    [InlineData(WriteDocuments)]
    [InlineData(DeleteDocuments)]
    [InlineData(ReadJobs)]
    [InlineData(ManageJobs)]
    [InlineData(ReadOwnNotifications)]
    public void CatalogIsExplicitAndCaseSensitive(string code)
    {
        IsKnown(code).Should().BeTrue();
        IsKnown(code.ToUpperInvariant()).Should().BeFalse();
        IsKnown(code + " ").Should().BeFalse();
        IsKnown(null).Should().BeFalse();
    }

    [Fact]
    public async Task UnknownPermissionAndInvalidScopeFailClosed()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);
        (await rbac.RequireAsync(null, ManageRoles, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await rbac.RequireAsync(0, ManageRoles, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await rbac.PermissionsAsync(0, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await rbac.RequireAsync(1, "organizations.*", token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EveryPermissionRequestIsFreshAndFailuresNeverGrant()
    {
        const long org = 9007199254740993L;
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        repository.SetupSequence(x => x.PermissionsAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success([new(ReadRequests)]))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success([]))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Failure(CommonErrors.DatabaseUnavailable()));
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);
        (await rbac.RequireAsync(org, ReadRequests, token)).ShouldSucceed().Should().Be(org);
        (await rbac.RequireAsync(org, ReadRequests, token)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await rbac.RequireAsync(org, ReadRequests, token)).ShouldFail().Code.Should().Be("DATABASE_UNAVAILABLE");
        repository.Verify(x => x.PermissionsAsync(org, 42, token), Times.Exactly(3));
    }

    [Theory]
    [InlineData("01")]
    [InlineData("9223372036854775808")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1 ")]
    [InlineData("1e2")]
    public async Task NoncanonicalRoleIdsNeverReachSql(string invalid)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);
        (await rbac.SetRoleAsync(new(1, invalid, new("Role", [])), token)).ShouldFail().Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        (await rbac.SetMemberAsync(new(1, 43, new(true, [invalid])), token)).ShouldFail().Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidNamesPermissionsAndMembershipStateNeverReachSql()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);
        foreach (var request in new SetOrganizationRoleRequest[]
        {
            new(null, []), new(" ", []), new(new string('x', 101), []), new("Name", null),
            new("Name", [null]), new("Name", ["REQUESTS.READ"]), new("Name", [ReadRequests, ReadRequests]),
            new("Name", Enumerable.Repeat<string?>(ReadRequests, 16).ToList())
        })
            (await rbac.SetRoleAsync(new(1, null, request), token)).ShouldFail().Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        foreach (var request in new SetOrganizationMemberRequest[]
        {
            new(null, []), new(true, null), new(false, ["1"]), new(true, ["1", "1"]), new(true, [null]),
            new(true, Enumerable.Range(1, 33).Select(x => (string?)x.ToString()).ToList())
        })
            (await rbac.SetMemberAsync(new(1, 43, request), token)).ShouldFail().Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        (await rbac.SetMemberAsync(new(1, 0, new(true, [])), token)).ShouldFail().Code.Should().Be("ORGANIZATION_RBAC_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CompleteCurrentCatalogOfFifteenPermissionsCanReachAuthoritativeSql()
    {
        var token = TestContext.Current.CancellationToken;
        List<string?> codes = [ManageRoles, ManageMembers, ReadRequests, ReadOwnRequests, ReadRequestNotes, ManageRequestCustomFields,
            WriteRequests, ApproveRequests, ExecuteRequests, ReadDocuments, WriteDocuments, DeleteDocuments, ReadJobs, ManageJobs, ReadOwnNotifications];
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        repository.Setup(x => x.SetRoleAsync(1, 42, null, "All permissions",
                It.Is<List<string?>>(actual => actual.SequenceEqual(codes)), token))
            .ReturnsAsync(Result<OrganizationRoleRefDto>.Success(new("1")));
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);
        (await rbac.SetRoleAsync(new(1, null, new("All permissions", codes)), token)).ShouldSucceed().RoleId.Should().Be("1");
        repository.VerifyAll();
    }

    [Fact]
    public async Task HandlersPreserveActorAndFullBigintAndForwardRepositoryDecisions()
    {
        const long org = 9007199254740993L;
        const long role = long.MaxValue;
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        repository.Setup(x => x.PermissionsAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success([new(ReadRequests)]));
        repository.Setup(x => x.RolesAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationRoleDto>>.Success([new(role.ToString(), "Role", [new(ReadRequests)])]));
        repository.Setup(x => x.MembersAsync(org, 42, token))
            .ReturnsAsync(Result<List<OrganizationMemberDto>>.Success([new(43, true, [new(role.ToString())])]));
        repository.Setup(x => x.SetRoleAsync(org, 42, role, "Role", It.Is<List<string?>>(codes => codes.SequenceEqual(new[] { ReadRequests })), token))
            .ReturnsAsync(Result<OrganizationRoleRefDto>.Success(new(role.ToString())));
        repository.Setup(x => x.SetMemberAsync(org, 42, 43, true, It.Is<List<string?>>(ids => ids.SequenceEqual(new[] { role.ToString() })), token))
            .ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseUnavailable()));
        var rbac = new OrganizationRbac(Actor(true, 42), repository.Object);

        (await new ListOrganizationPermissionsHandler(rbac).Handle(new(org), token)).ShouldSucceed().Should().ContainSingle();
        (await new ListOrganizationRolesHandler(rbac).Handle(new(org), token)).ShouldSucceed().Single().RoleId.Should().Be(role.ToString());
        (await new ListOrganizationMembersHandler(rbac).Handle(new(org), token)).ShouldSucceed().Single().UserId.Should().Be(43);
        (await new SetOrganizationRoleHandler(rbac).Handle(new(org, role.ToString(), new(" Role ", [ReadRequests])), token))
            .ShouldSucceed().RoleId.Should().Be(role.ToString());
        (await new SetOrganizationMemberHandler(rbac).Handle(new(org, 43, new(true, [role.ToString()])), token))
            .ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
        repository.VerifyAll();
    }
}
