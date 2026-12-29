using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Modules.Organizations.Infrastructure.Persistence;
using Modules.Organizations.Persistence;
using Moq;
using Moq.Protected;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

// Exercise the actual Dapper command/result contract without claiming a live SQL authorization test.
// AuthLive separately executes every stored procedure against SQL Server.
public sealed class OrganizationRbacRepositoryContractTests
{
    [Theory]
    [InlineData(1, "ORGANIZATION_NOT_FOUND")]
    [InlineData(2, "ORGANIZATION_FORBIDDEN")]
    [InlineData(3, "ORGANIZATION_RBAC_TARGET_NOT_FOUND")]
    [InlineData(4, "ORGANIZATION_RBAC_INVALID")]
    [InlineData(5, "ORGANIZATION_LAST_ADMIN")]
    [InlineData(6, "ORGANIZATION_ROLE_NAME_CONFLICT")]
    [InlineData(7, "ORGANIZATION_INVITATION_NOT_FOUND")]
    [InlineData(8, "ORGANIZATION_MEMBER_ALREADY_EXISTS")]
    [InlineData(99, "DATABASE_ERROR")]
    public async Task MapsDatabaseRejectionsWithoutAFalseGrant(int status, string code)
    {
        var token = TestContext.Current.CancellationToken;
        using var fixture = new RbacResponse(status, null);
        var repository = fixture.Repository;
        (await repository.PermissionsAsync(10, 42, token)).ShouldFail().Code.Should().Be(code);
        fixture.AssertCommand("dbo.sp_Organization_GetRbac", 10, 42);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("not json")]
    public async Task MalformedSuccessPayloadIsDatabaseFailure(string? payload)
    {
        var token = TestContext.Current.CancellationToken;
        using var fixture = new RbacResponse(0, payload);
        (await fixture.Repository.PermissionsAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Fact]
    public async Task DapperPassesExplicitActorAndOrganizationAndPreservesDecimalRoleIds()
    {
        const long org = 9007199254740993L;
        const string role = "9223372036854775807";
        var token = TestContext.Current.CancellationToken;
        using (var fixture = new RbacResponse(0, """[{"code":"requests.read"}]"""))
        {
            (await fixture.Repository.PermissionsAsync(org, 42, token)).ShouldSucceed().Single().Code.Should().Be("requests.read");
            fixture.AssertCommand("dbo.sp_Organization_GetRbac", org, 42);
            fixture.Value("ReadKind").Should().Be("permissions");
            fixture.AssertOpened(token);
        }
        using (var fixture = new RbacResponse(0, $$"""[{"roleId":"{{role}}","name":"Reader","permissions":[{"code":"requests.read"}]}]"""))
        {
            (await fixture.Repository.RolesAsync(org, 42, token)).ShouldSucceed().Single().RoleId.Should().Be(role);
            fixture.AssertCommand("dbo.sp_Organization_GetRbac", org, 42);
            fixture.Value("ReadKind").Should().Be("roles");
        }
        using (var fixture = new RbacResponse(0, $$"""[{"userId":43,"isActive":true,"roles":[{"roleId":"{{role}}"}]}]"""))
        {
            (await fixture.Repository.MembersAsync(org, 42, token)).ShouldSucceed().Single().Roles.Single().RoleId.Should().Be(role);
            fixture.AssertCommand("dbo.sp_Organization_GetRbac", org, 42);
            fixture.Value("ReadKind").Should().Be("members");
        }
        using (var fixture = new RbacResponse(0, $$"""{"roleId":"{{role}}"}"""))
        {
            (await fixture.Repository.SetRoleAsync(org, 42, long.MaxValue, "Reader", ["requests.read"], token))
                .ShouldSucceed().RoleId.Should().Be(role);
            fixture.AssertCommand("dbo.sp_Organization_SetRole", org, 42);
            fixture.Value("RoleId").Should().Be(long.MaxValue);
            fixture.Value("Name").Should().Be("Reader");
            fixture.Value("PermissionCodes").Should().Be("""["requests.read"]""");
        }
        using (var fixture = new RbacResponse(0, "true"))
        {
            (await fixture.Repository.SetMemberAsync(org, 42, 43, true, [role], token)).ShouldSucceed().Should().BeTrue();
            fixture.AssertCommand("dbo.sp_Organization_SetMember", org, 42);
            fixture.Value("TargetUserId").Should().Be(43);
            fixture.Value("IsActive").Should().Be(true);
            fixture.Value("RoleIds").Should().Be($$"""["{{role}}"]""");
        }
    }

    [Fact]
    public async Task InvitationDapperContractPassesOnlyHashAndReturnsScopedMetadata()
    {
        const long org = 9007199254740993L;
        const string invitation = "9223372036854775807";
        var token = TestContext.Current.CancellationToken;
        var hash = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        using (var fixture = new RbacResponse(0, $$"""{"invitationId":"{{invitation}}","expiresAtUtc":"2026-12-27T03:00:00Z"}"""))
        {
            (await fixture.Repository.IssueInvitationAsync(org, 42, 43, ["1"], hash, token))
                .ShouldSucceed().InvitationId.Should().Be(invitation);
            fixture.AssertCommand("dbo.sp_Organization_IssueInvitation", org, 42);
            fixture.Value("TargetUserId").Should().Be(43);
            fixture.Value("RoleIds").Should().Be("""["1"]""");
            Assert.True(fixture.Value("TokenHash") is byte[] persisted &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(persisted, hash), "Incorrect token hash parameter.");
        }
        using (var fixture = new RbacResponse(0, $$"""{"organizationId":"{{org}}"}"""))
        {
            (await fixture.Repository.AcceptInvitationAsync(org, 43, hash, token)).ShouldSucceed().OrganizationId.Should().Be(org.ToString());
            fixture.AssertCommand("dbo.sp_Organization_AcceptInvitation", org, 43);
            Assert.True(fixture.Value("TokenHash") is byte[] persisted &&
                System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(persisted, hash), "Incorrect token hash parameter.");
        }
        using (var fixture = new RbacResponse(0, $$"""[{"invitationId":"{{invitation}}","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending","roles":[{"roleId":"1"}]}]"""))
        {
            (await fixture.Repository.ListInvitationsAsync(org, 42, token)).ShouldSucceed().Single().InvitationId.Should().Be(invitation);
            fixture.AssertCommand("dbo.sp_Organization_ListInvitations", org, 42);
        }
        using (var fixture = new RbacResponse(0, "true"))
        {
            (await fixture.Repository.RevokeInvitationAsync(org, 42, long.MaxValue, token)).ShouldSucceed().Should().BeTrue();
            fixture.AssertCommand("dbo.sp_Organization_RevokeInvitation", org, 42);
            fixture.Value("InvitationId").Should().Be(long.MaxValue);
        }
    }

    [Theory]
    [InlineData("roles-missing", "roles", """[{"roleId":"1","name":"Empty"}]""")]
    [InlineData("roles-null", "roles", """[{"roleId":"1","name":"Empty","permissions":null}]""")]
    [InlineData("roles-null-item", "roles", """[{"roleId":"1","name":"Empty","permissions":[null]}]""")]
    [InlineData("roles-null-row", "roles", "[null]")]
    [InlineData("members-missing", "members", """[{"userId":43,"isActive":false}]""")]
    [InlineData("members-null", "members", """[{"userId":43,"isActive":false,"roles":null}]""")]
    [InlineData("members-null-item", "members", """[{"userId":43,"isActive":false,"roles":[null]}]""")]
    [InlineData("members-null-row", "members", "[null]")]
    [InlineData("invitations-missing", "invitations", """[{"invitationId":"1","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending"}]""")]
    [InlineData("invitations-null", "invitations", """[{"invitationId":"1","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending","roles":null}]""")]
    [InlineData("invitations-null-item", "invitations", """[{"invitationId":"1","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending","roles":[null]}]""")]
    [InlineData("invitations-null-row", "invitations", "[null]")]
    [InlineData("permission-null-row", "permissions", "[null]")]
    [InlineData("permission-null-code", "permissions", """[{"code":null}]""")]
    [InlineData("mixed-permission-rows", "permissions", """[{"code":"requests.read"},null]""")]
    [InlineData("mixed-role-rows", "roles", """[{"roleId":"1","name":"Reader","permissions":[{"code":"requests.read"}]},null]""")]
    [InlineData("mixed-member-rows", "members", """[{"userId":43,"isActive":true,"roles":[{"roleId":"1"}]},null]""")]
    [InlineData("mixed-invitation-rows", "invitations", """[{"invitationId":"1","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending","roles":[{"roleId":"1"}]},null]""")]
    public async Task InvalidRequiredRowsNeverEscapeAsSuccessfulDtos(string caseName, string kind, string payload)
    {
        var token = TestContext.Current.CancellationToken;
        using var fixture = new RbacResponse(0, payload);
        switch (kind)
        {
            case "roles":
                (await fixture.Repository.RolesAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
                break;
            case "members":
                (await fixture.Repository.MembersAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
                break;
            case "invitations":
                (await fixture.Repository.ListInvitationsAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
                break;
            default:
                (await fixture.Repository.PermissionsAsync(10, 42, token)).ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
                break;
        }
    }

    [Fact]
    public async Task EmptyCollectionsRemainExplicitValidDomainDtos()
    {
        var token = TestContext.Current.CancellationToken;
        using (var fixture = new RbacResponse(0, """[{"roleId":"1","name":"Empty","permissions":[]}]"""))
            (await fixture.Repository.RolesAsync(10, 42, token)).ShouldSucceed().Single().Permissions.Should().NotBeNull().And.BeEmpty();
        using (var fixture = new RbacResponse(0, """[{"userId":43,"isActive":false,"roles":[]}]"""))
            (await fixture.Repository.MembersAsync(10, 42, token)).ShouldSucceed().Single().Roles.Should().NotBeNull().And.BeEmpty();
        using (var fixture = new RbacResponse(0, """[{"invitationId":"1","targetUserId":43,"issuerUserId":42,"expiresAtUtc":"2026-12-27T03:00:00Z","state":"pending","roles":[]}]"""))
            (await fixture.Repository.ListInvitationsAsync(10, 42, token)).ShouldSucceed().Single().Roles.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task OriginalMembershipRepositoryAlsoExercisesSuccessfulDapperPath()
    {
        const long org = 9007199254740993L;
        var token = TestContext.Current.CancellationToken;
        using (var fixture = new RbacResponse([("Id", typeof(long), org), ("Name", typeof(string), "Fixture")]))
        {
            var value = (await fixture.MembershipRepository.ListAsync(42, token)).ShouldSucceed().Single();
            value.OrganizationId.Should().Be(org.ToString());
            value.Name.Should().Be("Fixture");
            fixture.CommandText.Should().Be("dbo.sp_Organization_ListByUser");
            fixture.Value("UserId").Should().Be(42);
            fixture.AssertOpened(token);
        }
        foreach (var active in new[] { true, false })
        {
            using var fixture = new RbacResponse([("HasMembership", typeof(bool), active)]);
            (await fixture.MembershipRepository.HasMembershipAsync(42, org, token)).ShouldSucceed().Should().Be(active);
            fixture.CommandText.Should().Be("dbo.sp_Organization_HasMembership");
            fixture.Value("UserId").Should().Be(42);
            fixture.Value("OrganizationId").Should().Be(org);
        }
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"WORK_CONTEXT_NOT_FOUND")]
    [InlineData(4,"WORK_CONTEXT_INVALID")]
    [InlineData(6,"WORK_CONTEXT_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task WorkContextStatusMapsExpectedErrors(int status,string code)
    {
        using var fixture=new RbacResponse(status,null);
        var token=TestContext.Current.CancellationToken;
        (await fixture.ContextRepository.ExecuteAsync(10,42,new("read",null,null,null,null,null,null,null,null,null,null,null),token)).ShouldFail().Code.Should().Be(code);
    }
    [Theory]
    [InlineData("null")]
    [InlineData("bad json")]
    public async Task WorkContextMalformedPayloadFails(string payload)
    {
        using var fixture=new RbacResponse(0,payload);
        (await fixture.ContextRepository.ExecuteAsync(10,42,new("read",null,null,null,null,null,null,null,null,null,null,null),
            TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }
    [Fact]
    public async Task WorkContextPassesExplicitActorAndDateParameters()
    {
        using var fixture=new RbacResponse(0,"""{"branches":[],"centers":[],"years":[],"periods":[],"drafts":[],"assignments":[]}""");
        var token=TestContext.Current.CancellationToken;
        (await fixture.ContextRepository.ExecuteAsync(10,42,new("year","FY",null,null,null,null,new DateOnly(2027,1,1),new DateOnly(2027,12,31),null,null,null,null),token))
            .ShouldSucceed().Years.Should().BeEmpty();
        fixture.AssertCommand("dbo.sp_Organization_WorkContext",10,42);
        fixture.Value("Action").Should().Be("year");
        fixture.Value("StartsOn").Should().Be(new DateTime(2027,1,1));
        fixture.Value("EndsOn").Should().Be(new DateTime(2027,12,31));
        fixture.AssertOpened(token);
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"ORGANIZATION_SETTINGS_BRANCH_UNAVAILABLE")]
    [InlineData(4,"ORGANIZATION_SETTINGS_INVALID")]
    [InlineData(5,"ORGANIZATION_SETTINGS_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task SettingsStatusMapsExpectedErrors(int status,string code)
    {
        using var fixture = new RbacResponse(status,null);
        (await fixture.SettingsRepository.ReadAsync(10,42,null,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be(code);
    }
    [Theory]
    [InlineData("null", "null")]
    [InlineData("invalid-json", "bad json")]
    [InlineData("branch-mismatch", """{"branchId":"12","importEnabled":null,"defaultPageSize":null,"effectiveImportEnabled":true,"effectiveDefaultPageSize":20,"version":"0000000000000000"}""")]
    [InlineData("inconsistent-import", """{"branchId":null,"importEnabled":true,"defaultPageSize":20,"effectiveImportEnabled":false,"effectiveDefaultPageSize":20,"version":"1122334455667788"}""")]
    [InlineData("inconsistent-page-size", """{"branchId":null,"importEnabled":true,"defaultPageSize":50,"effectiveImportEnabled":true,"effectiveDefaultPageSize":20,"version":"1122334455667788"}""")]
    public async Task SettingsMalformedPayloadFails(string caseName, string payload)
    {
        using var fixture = new RbacResponse(0,payload);
        (await fixture.SettingsRepository.ReadAsync(10,42,null,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
    }
    [Fact]
    public async Task SettingsDapperContractPreservesBranchAndTypedValues()
    {
        var token=TestContext.Current.CancellationToken;
        using(var absent=new RbacResponse(0,"""{"branchId":null,"importEnabled":null,"defaultPageSize":null,"effectiveImportEnabled":true,"effectiveDefaultPageSize":20,"version":"0000000000000000"}"""))
            (await absent.SettingsRepository.ReadAsync(10,42,null,token)).ShouldSucceed().ImportEnabled.Should().BeNull();
        using var fixture=new RbacResponse(0,"""{"branchId":"11","importEnabled":false,"defaultPageSize":50,"effectiveImportEnabled":false,"effectiveDefaultPageSize":50,"version":"1122334455667788"}""");
        (await fixture.SettingsRepository.WriteAsync(10,42,11,new byte[8],false,50,token)).ShouldSucceed().EffectiveDefaultPageSize.Should().Be(50);
        fixture.AssertCommand("dbo.sp_Organization_Settings",10,42);
        fixture.Value("BranchId").Should().Be(11L);
        fixture.Value("ImportEnabled").Should().Be(false);
        fixture.Value("Write").Should().Be(true);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(new byte[8]);
        fixture.Value("DefaultPageSize").Should().Be(50);
        fixture.AssertOpened(token);
    }

    [Theory]
    [InlineData(1,"ORGANIZATION_NOT_FOUND")]
    [InlineData(2,"ORGANIZATION_FORBIDDEN")]
    [InlineData(3,"DOCUMENT_SERIES_YEAR_UNAVAILABLE")]
    [InlineData(4,"DOCUMENT_SERIES_INVALID")]
    [InlineData(5,"DOCUMENT_SERIES_CONFLICT")]
    [InlineData(99,"DATABASE_ERROR")]
    public async Task SeriesStatusMapsExpectedErrors(int status,string code)
    {
        using var fixture = new RbacResponse(status,null);
        (await fixture.SeriesRepository.ReadAsync(10,42,11,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be(code);
    }
    [Theory]
    [InlineData("null")]
    [InlineData("bad json")]
    [InlineData("""{"fiscalYearId":"12","prefix":"LAB","lastIssued":1,"version":"1020304050607080"}""")]
    [InlineData("""{"fiscalYearId":"11","prefix":"LAB","lastIssued":-1,"version":"1020304050607080"}""")]
    [InlineData("""{"fiscalYearId":"11","prefix":"lab","lastIssued":1,"version":"1020304050607080"}""")]
    [InlineData("""{"fiscalYearId":"11","prefix":null,"lastIssued":1,"version":"0000000000000000"}""")]
    public async Task SeriesMalformedPayloadFails(string payload)
    {
        using var fixture = new RbacResponse(0,payload);
        (await fixture.SeriesRepository.ReadAsync(10,42,11,TestContext.Current.CancellationToken)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }
    [Fact]
    public async Task SeriesDapperContractPreservesCanonicalYearAndPrefix()
    {
        var token=TestContext.Current.CancellationToken;
        using(var absent=new RbacResponse(0,"""{"fiscalYearId":"11","prefix":null,"lastIssued":0,"version":"0000000000000000"}"""))
            (await absent.SeriesRepository.ReadAsync(10,42,11,token)).ShouldSucceed().Prefix.Should().BeNull();
        using var fixture=new RbacResponse(0,"""{"fiscalYearId":"11","prefix":"LAB","lastIssued":0,"version":"1122334455667788"}""");
        (await fixture.SeriesRepository.WriteAsync(10,42,11,"LAB",new byte[8],token)).ShouldSucceed().Prefix.Should().Be("LAB");
        fixture.AssertCommand("dbo.sp_Organization_DocumentSeries",10,42);
        fixture.Value("FiscalYearId").Should().Be(11L);
        fixture.Value("Prefix").Should().Be("LAB");
        fixture.Value("Write").Should().Be(true);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(new byte[8]);
        fixture.AssertOpened(token);
    }

    [Theory]
    [InlineData("minimum", 10, 10, "1122334455667788", true)]
    [InlineData("maximum", 100, 100, "1122334455667788", true)]
    [InlineData("below", 9, 9, "1122334455667788", false)]
    [InlineData("above", 101, 101, "1122334455667788", false)]
    [InlineData("inherited-minimum", null, 10, "1122334455667788", true)]
    [InlineData("inherited-maximum", null, 100, "1122334455667788", true)]
    [InlineData("inherited-below", null, 9, "1122334455667788", false)]
    [InlineData("inherited-above", null, 101, "1122334455667788", false)]
    [InlineData("mixed-version", null, 20, "Z122334455667788", false)]
    public async Task SettingsResponseEnforcesBoundsAndHexVersion(string caseName, int? configured, int effective,
        string version, bool valid)
    {
        var token = TestContext.Current.CancellationToken;
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            branchId = (string?)null, importEnabled = (bool?)null, defaultPageSize = configured,
            effectiveImportEnabled = true, effectiveDefaultPageSize = effective, version
        });
        using var fixture = new RbacResponse(0, payload);
        var result = await fixture.SettingsRepository.ReadAsync(10, 42, null, token);
        if (valid)
        {
            var value = result.ShouldSucceed();
            value.DefaultPageSize.Should().Be(configured, "fixture case {0}", caseName);
            value.EffectiveDefaultPageSize.Should().Be(effective);
            value.Version.Should().Be(version);
        }
        else result.ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
    }

    [Theory]
    [InlineData("maximum", 999999, "1122334455667788", true)]
    [InlineData("above", 1000000, "1122334455667788", false)]
    [InlineData("mixed-version", 1, "Z122334455667788", false)]
    public async Task SeriesResponseEnforcesMaximumAndHexVersion(string caseName, int lastIssued, string version, bool valid)
    {
        var token = TestContext.Current.CancellationToken;
        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            fiscalYearId = "11", prefix = "LAB", lastIssued, version
        });
        using var fixture = new RbacResponse(0, payload);
        var result = await fixture.SeriesRepository.ReadAsync(10, 42, 11, token);
        if (valid)
        {
            var value = result.ShouldSucceed();
            value.LastIssued.Should().Be(lastIssued, "fixture case {0}", caseName);
            value.Version.Should().Be(version);
        }
        else result.ShouldFail().Code.Should().Be("DATABASE_ERROR", "fixture case {0}", caseName);
    }

    private sealed class RbacResponse : IDisposable
    {
        private readonly DataTable _table = new();
        private readonly SqlCommand _parameters = new();
        private readonly Mock<DbCommand> _command = new();

        public OrganizationRbacRepository Repository { get; }
        public OrganizationRepository MembershipRepository { get; }
        public WorkContextRepository ContextRepository { get; }
        public OrganizationSettingsRepository SettingsRepository { get; }
        public DocumentSeriesRepository SeriesRepository { get; }
        public string CommandText => _command.Object.CommandText;
        private readonly List<CancellationToken> _openedWith = [];

        public void AssertOpened(CancellationToken token) => _openedWith.Should().ContainSingle().Which.Should().Be(token);

        public RbacResponse(int status, string? payload)
            : this([("Status", typeof(int), status), ("Payload", typeof(string), (object?)payload ?? DBNull.Value)])
        {
        }

        public RbacResponse((string Name, Type Type, object Value)[] columns)
        {
            foreach (var column in columns)
                _table.Columns.Add(column.Name, column.Type);
            _table.Rows.Add(columns.Select(x => x.Value).ToArray());
            _command.SetupAllProperties();
            _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
            _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(() => new SqlParameter());
            _command.Protected()
                .Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync", ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(() => _table.CreateDataReader());
            var connection = new Mock<DbConnection>();
            connection.SetupGet(x => x.State).Returns(ConnectionState.Open);
            connection.Setup(x => x.OpenAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(token => _openedWith.Add(token)).Returns(Task.CompletedTask);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
            var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
            factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
            Repository = new OrganizationRbacRepository(factory.Object, new RecordingLogger<OrganizationRbacRepository>());
            MembershipRepository = new OrganizationRepository(factory.Object, new RecordingLogger<OrganizationRepository>());
            ContextRepository = new WorkContextRepository(factory.Object,new RecordingLogger<WorkContextRepository>());
            SettingsRepository = new OrganizationSettingsRepository(factory.Object,new RecordingLogger<OrganizationSettingsRepository>());
            SeriesRepository = new DocumentSeriesRepository(factory.Object,new RecordingLogger<DocumentSeriesRepository>());
        }

        public object Value(string name) => _parameters.Parameters[name].Value!;

        public void AssertCommand(string procedure, long organizationId, int actorUserId)
        {
            _command.Object.CommandText.Should().Be(procedure);
            _command.Object.CommandType.Should().Be(CommandType.StoredProcedure);
            Value("OrganizationId").Should().Be(organizationId);
            Value("ActorUserId").Should().Be(actorUserId);
        }

        public void Dispose()
        {
            _parameters.Dispose();
            _table.Dispose();
        }
    }
}
