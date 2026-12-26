using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Organizations.Contracts;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

public sealed class OrganizationRbacLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task GrantsAndRevocationsAreScopedFreshAndAtomic()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        using var c = factory.CreateClient();
        using var outsider = factory.CreateClient();
        using var anonymous = factory.CreateClient();

        var aId = await Register(a, token);
        var bId = await Register(b, token);
        var cId = await Register(c, token);
        var outsiderId = await Register(outsider, token);
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(token);
        long first = 0, second = 0;
        try
        {
            first = await CreateOrg(db, token);
            second = await CreateOrg(db, token);
            var firstAdmin = await SeedRole(db, first, "Admin", [ManageRoles, ManageMembers, ReadRequests], token);
            var secondAdmin = await SeedRole(db, second, "Admin", [ManageRoles, ManageMembers, ReadRequests], token);
            var lower = await SeedRole(db, first, "Member manager", [ManageMembers, ReadRequests], token);

            await SeedMember(db, first, aId, firstAdmin, token);
            await SeedMember(db, first, cId, firstAdmin, token);
            await SeedMember(db, first, bId, lower, token);
            await SeedMember(db, second, bId, secondAdmin, token);

            await Status(anonymous.GetAsync(Path(first, "permissions"), token), HttpStatusCode.Unauthorized);
            await Status(outsider.GetAsync(Path(first, "permissions"), token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(a.GetAsync(Path(second, "roles"), token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(a.GetAsync(Path(0, "permissions"), token), HttpStatusCode.BadRequest, "ORGANIZATION_SCOPE_REQUIRED");
            (await Permissions(a, first, token)).Should().BeEquivalentTo([ManageRoles, ManageMembers, ReadRequests]);
            (await Permissions(b, first, token)).Should().BeEquivalentTo([ManageMembers, ReadRequests]);
            (await Permissions(b, second, token)).Should().BeEquivalentTo([ManageRoles, ManageMembers, ReadRequests]);

            // A valid bearer never implies an active organization boundary.
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.Organizations SET IsActive=0 WHERE Id=@org",
                new { org = second }, cancellationToken: token));
            await Status(b.GetAsync(Path(second, "permissions"), token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.Organizations SET IsActive=1 WHERE Id=@org",
                new { org = second }, cancellationToken: token));
            (await Permissions(b, second, token)).Should().Contain(ManageRoles);

            using (var roleList = await a.GetAsync(Path(first, "roles"), token))
            {
                roleList.StatusCode.Should().Be(HttpStatusCode.OK);
                var roles = await roleList.Content.ReadFromJsonAsync<List<OrganizationRoleDto>>(token);
                roles!.Select(x => x.RoleId).Should().BeEquivalentTo([firstAdmin.ToString(), lower.ToString()]);
                roles!.SelectMany(x => x.Permissions).Should().Contain(x => x.Code == ManageRoles);
            }
            using (var memberList = await a.GetAsync(Path(first, "members"), token))
            {
                memberList.StatusCode.Should().Be(HttpStatusCode.OK);
                var members = await memberList.Content.ReadFromJsonAsync<List<OrganizationMemberDto>>(token);
                members!.Select(x => x.UserId).Should().BeEquivalentTo([aId, bId, cId]);
            }

            await Status(b.PostAsJsonAsync(Path(first, "roles"), new SetOrganizationRoleRequest("Escalation", [ManageRoles]), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            // Admin A lacks requests.approve; cannot create or grant it.
            await Status(a.PostAsJsonAsync(Path(first, "roles"), new SetOrganizationRoleRequest("Approval", [ApproveRequests]), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(a.PostAsJsonAsync(Path(first, "roles"), new SetOrganizationRoleRequest("Invalid", ["unknown.code"]), token),
                HttpStatusCode.BadRequest, "ORGANIZATION_RBAC_INVALID");
            await Status(a.PostAsJsonAsync(Path(first, "roles"), new SetOrganizationRoleRequest("Admin", []), token),
                HttpStatusCode.Conflict, "ORGANIZATION_ROLE_NAME_CONFLICT");
            await Status(a.PutAsJsonAsync(Path(first, $"roles/{secondAdmin}"), new SetOrganizationRoleRequest("Cross", []), token),
                HttpStatusCode.NotFound, "ORGANIZATION_RBAC_TARGET_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Path(first, "roles/01"), new SetOrganizationRoleRequest("Malformed", []), token),
                HttpStatusCode.BadRequest, "ORGANIZATION_RBAC_INVALID");
            await Status(b.PutAsJsonAsync(Path(first, $"members/{bId}"), new SetOrganizationMemberRequest(true, [firstAdmin.ToString()]), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(b.PutAsJsonAsync(Path(first, $"members/{aId}"), new SetOrganizationMemberRequest(true, []), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(a.PutAsJsonAsync(Path(first, $"members/{bId}"), new SetOrganizationMemberRequest(true, [secondAdmin.ToString()]), token),
                HttpStatusCode.NotFound, "ORGANIZATION_RBAC_TARGET_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Path(first, $"members/{outsiderId}"), new SetOrganizationMemberRequest(true, []), token),
                HttpStatusCode.NotFound, "ORGANIZATION_RBAC_TARGET_NOT_FOUND");
            await Status(a.PutAsJsonAsync(Path(first, $"members/{int.MaxValue}"), new SetOrganizationMemberRequest(true, []), token),
                HttpStatusCode.NotFound, "ORGANIZATION_RBAC_TARGET_NOT_FOUND");

            // The database itself rejects cross-organization references even for a direct SQL writer.
            var badFk = () => db.ExecuteAsync(new CommandDefinition(
                "INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role)",
                new { org = first, user = bId, role = secondAdmin }, cancellationToken: token));
            (await badFk.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
            foreach (var invalidCode in new[] { "unknown.code", "REQUESTS.WRITE", "requests.write " })
            {
                var badCode = () => db.ExecuteAsync(new CommandDefinition(
                    "INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,@code)",
                    new { org = first, role = lower, code = invalidCode }, cancellationToken: token));
                (await badCode.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
            }
            using (var malformedBody = new StringContent("{\"isActive\":true,\"roleIds\":[9007199254740993]}",
                System.Text.Encoding.UTF8, "application/json"))
                await Status(a.PutAsync(Path(first, $"members/{bId}"), malformedBody, token), HttpStatusCode.BadRequest);

            string reader;
            using (var response = await a.PostAsJsonAsync(Path(first, "roles"), new SetOrganizationRoleRequest("Reader", [ReadRequests]), token))
            {
                response.StatusCode.Should().Be(HttpStatusCode.Created);
                reader = (await response.Content.ReadFromJsonAsync<OrganizationRoleRefDto>(token))!.RoleId;
            }

            // Hold the same organization lock as every RBAC write, enqueue an HTTP member
            // mutation, then revoke the actor's permission before releasing it. SQL must
            // recheck authorization after waiting, not trust a stale preflight permission.
            await using (var transaction = (SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition(
                    "SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@org",
                    new { org = first }, transaction, cancellationToken: token));
                var pending = b.PutAsJsonAsync(Path(first, $"members/{bId}"), new SetOrganizationMemberRequest(true, []), token);
                await using var observation = new SqlConnection(cs);
                await observation.OpenAsync(token);
                var blocked = false;
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    blocked = await observation.QuerySingleAsync<bool>(new CommandDefinition(
                        "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id=@blocker) THEN 1 ELSE 0 END AS BIT)",
                        new { blocker = db.ServerProcessId }, cancellationToken: token));
                    if (blocked) break;
                    await Task.Delay(TimeSpan.FromMilliseconds(50), token);
                }
                // CI uses its disposable SA connection; the DMV is an observed lock wait,
                // not an arbitrary sleep or a production database inspection.
                await db.ExecuteAsync(new CommandDefinition(
                    "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode=@code",
                    new { org = first, role = lower, code = ManageMembers }, transaction, cancellationToken: token));
                await transaction.CommitAsync(token);
                await Status(pending, HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
                blocked.Should().BeTrue("the HTTP operation must have reached the organization lock");
            }

            await Status(a.PutAsJsonAsync(Path(first, $"roles/{lower}"), new SetOrganizationRoleRequest("Restricted", [ReadRequests]), token),
                HttpStatusCode.OK);
            (await Permissions(b, first, token)).Should().BeEquivalentTo([ReadRequests]);
            await Status(b.GetAsync(Path(first, "members"), token), HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(a.PutAsJsonAsync(Path(first, $"members/{bId}"), new SetOrganizationMemberRequest(true, [reader]), token),
                HttpStatusCode.NoContent);
            (await Permissions(b, first, token)).Should().BeEquivalentTo([ReadRequests]);
            await Status(a.PutAsJsonAsync(Path(first, $"members/{bId}"), new SetOrganizationMemberRequest(false, []), token),
                HttpStatusCode.NoContent);
            await Status(b.GetAsync(Path(first, "permissions"), token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            (await Permissions(b, second, token)).Should().Contain(ManageRoles);

            // Two administrators try to remove themselves concurrently. Only one can succeed.
            var changes = await Task.WhenAll(
                a.PutAsJsonAsync(Path(first, $"members/{aId}"), new SetOrganizationMemberRequest(true, []), token),
                c.PutAsJsonAsync(Path(first, $"members/{cId}"), new SetOrganizationMemberRequest(true, []), token));
            try
            {
                changes.Select(x => x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
                (await changes.Single(x => x.StatusCode == HttpStatusCode.Conflict).Content.ReadAsStringAsync(token))
                    .Should().Contain("ORGANIZATION_LAST_ADMIN");
            }
            finally
            {
                foreach (var response in changes) response.Dispose();
            }

            var admin = changes[0].StatusCode == HttpStatusCode.Conflict ? a : c;
            await Status(admin.PutAsJsonAsync(Path(first, $"roles/{firstAdmin}"), new SetOrganizationRoleRequest("No admin", [ReadRequests]), token),
                HttpStatusCode.Conflict, "ORGANIZATION_LAST_ADMIN");
            (await Permissions(admin, first, token)).Should().BeEquivalentTo([ManageRoles, ManageMembers, ReadRequests]);
            // Exactly five successful writes; denials leave no audit or partial role rows.
            (await db.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.OrganizationRbacAudit WHERE OrganizationId=@org", new { org = first }, cancellationToken: token)))
                .Should().Be(5);
        }
        finally
        {
            foreach (var org in new[] { first, second }.Where(x => x > 0))
            {
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationRbacAudit WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """, new { org }, cancellationToken: token));
            }
        }
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task SettingsInheritAndOverrideWithCurrentMembershipAndVersion()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var admin = factory.CreateClient();
        using var reader = factory.CreateClient();
        using var other = factory.CreateClient();
        var adminId = await Register(admin, token);
        var readerId = await Register(reader, token);
        _ = await Register(other, token);
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(token);
        var org = await CreateOrg(db, token);
        try
        {
            var adminRole = await SeedRole(db, org, "Settings manager", [ManageRoles], token);
            var readerRole = await SeedRole(db, org, "Reader", [ReadRequests], token);
            await SeedMember(db, org, adminId, adminRole, token);
            await SeedMember(db, org, readerId, readerRole, token);
            var branch = await db.QuerySingleAsync<long>(new CommandDefinition(
                "INSERT dbo.OrganizationBranches(OrganizationId,Name) OUTPUT INSERTED.BranchId VALUES(@org,'Settings branch')",
                new { org }, cancellationToken: token));
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationBranchMembers VALUES(@org,@branch,@adminId)",
                new { org, branch, adminId }, cancellationToken: token));
            var path = Path(org, "settings");
            var branchPath = path + "?branchId=" + branch;
            var initial = (await admin.GetFromJsonAsync<OrganizationSettingsDto>(path, token))!;
            initial.Version.Should().Be("0000000000000000");
            initial.EffectiveImportEnabled.Should().BeTrue();
            initial.EffectiveDefaultPageSize.Should().Be(20);
            await Status(other.GetAsync(path, token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(reader.GetAsync(branchPath, token), HttpStatusCode.NotFound, "ORGANIZATION_SETTINGS_BRANCH_UNAVAILABLE");
            await Status(admin.GetAsync(path + "?branchId=01", token), HttpStatusCode.BadRequest, "ORGANIZATION_SETTINGS_INVALID");
            await Status(reader.PutAsJsonAsync(path, new SetOrganizationSettingsRequest(initial.Version, false, 50), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            var update = new SetOrganizationSettingsRequest(initial.Version, false, 50);
            var attempts = await Task.WhenAll(admin.PutAsJsonAsync(path, update, token), admin.PutAsJsonAsync(path, update, token));
            try
            {
                attempts.Select(x => x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
            }
            finally { foreach (var response in attempts) response.Dispose(); }
            var masked = (await reader.GetFromJsonAsync<OrganizationSettingsDto>(path, token))!;
            masked.ImportEnabled.Should().BeNull();
            masked.EffectiveImportEnabled.Should().BeFalse();
            masked.EffectiveDefaultPageSize.Should().Be(50);
            using (var grid = await reader.GetAsync(Path(org, "datatable/LabRequests/definition"), token))
            {
                grid.StatusCode.Should().Be(HttpStatusCode.OK);
                using var json = System.Text.Json.JsonDocument.Parse(await grid.Content.ReadAsStringAsync(token));
                json.RootElement.GetProperty("defaultPageSize").GetInt32().Should().Be(50);
            }
            var inherited = (await admin.GetFromJsonAsync<OrganizationSettingsDto>(branchPath, token))!;
            inherited.EffectiveImportEnabled.Should().BeFalse();
            inherited.EffectiveDefaultPageSize.Should().Be(50);
            using var branchWrite = await admin.PutAsJsonAsync(branchPath, new SetOrganizationSettingsRequest(inherited.Version, true, null), token);
            branchWrite.StatusCode.Should().Be(HttpStatusCode.OK);
            var overridden = (await branchWrite.Content.ReadFromJsonAsync<OrganizationSettingsDto>(token))!;
            overridden.EffectiveImportEnabled.Should().BeTrue();
            overridden.EffectiveDefaultPageSize.Should().Be(50);
            using var reset = await admin.PutAsJsonAsync(branchPath, new SetOrganizationSettingsRequest(overridden.Version, null, null), token);
            reset.StatusCode.Should().Be(HttpStatusCode.OK);
            (await reset.Content.ReadFromJsonAsync<OrganizationSettingsDto>(token))!.EffectiveImportEnabled.Should().BeFalse();
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@org AND BranchId=@branch AND UserId=@adminId",
                new { org, branch, adminId }, cancellationToken: token));
            await Status(admin.GetAsync(branchPath, token), HttpStatusCode.NotFound, "ORGANIZATION_SETTINGS_BRANCH_UNAVAILABLE");
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.OrganizationSettingsAudit WHERE OrganizationId=@org",
                new { org }, cancellationToken: token))).Should().Be(3);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationSettingsAudit WHERE OrganizationId=@org;
                DELETE dbo.OrganizationSettings WHERE OrganizationId=@org;
                DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@org;
                DELETE dbo.OrganizationBranches WHERE OrganizationId=@org;
                DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                DELETE dbo.Organizations WHERE Id=@org;
                """,new { org }, cancellationToken: token));
        }
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task SettingsScopeUniquenessIncludesNullCompanyScope()
    {
        var token = TestContext.Current.CancellationToken;
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(token);
        await using var transaction = await db.BeginTransactionAsync(token);
        var organizations = (await db.QueryAsync<long>(new CommandDefinition(
            "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@first,1),(@second,1)",
            new { first = $"Scope-{Guid.NewGuid():N}", second = $"Scope-{Guid.NewGuid():N}" },
            transaction, cancellationToken: token))).ToArray();
        var org = organizations[0];
        var secondOrg = organizations[1];
        var branch = await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationBranches(OrganizationId,Name) OUTPUT INSERTED.BranchId VALUES(@org,'Scope branch')",
            new { org }, transaction, cancellationToken: token));
        await db.ExecuteAsync(new CommandDefinition(
            "INSERT dbo.OrganizationSettings(OrganizationId,BranchId) VALUES(@org,NULL),(@secondOrg,NULL),(@org,@branch)",
            new { org, secondOrg, branch }, transaction, cancellationToken: token));

        var duplicateCompany = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteAsync(new CommandDefinition(
            "INSERT dbo.OrganizationSettings(OrganizationId,BranchId) VALUES(@org,NULL)",
            new { org }, transaction, cancellationToken: token)));
        duplicateCompany.Number.Should().Be(2601);
        var duplicateBranch = await Assert.ThrowsAsync<SqlException>(() => db.ExecuteAsync(new CommandDefinition(
            "INSERT dbo.OrganizationSettings(OrganizationId,BranchId) VALUES(@org,@branch)",
            new { org, branch }, transaction, cancellationToken: token)));
        duplicateBranch.Number.Should().Be(2601);
        (await db.QuerySingleAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM dbo.OrganizationSettings WHERE OrganizationId IN (@org,@secondOrg)",
            new { org, secondOrg }, transaction, cancellationToken: token))).Should().Be(3);
        await transaction.RollbackAsync(token);
    }

    private static string Path(long org, string resource) => $"/api/organizations/{org}/{resource}";

    private static async Task<string[]> Permissions(HttpClient client, long org, CancellationToken token)
    {
        using var response = await client.GetAsync(Path(org, "permissions"), token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var permissions = await response.Content.ReadFromJsonAsync<List<OrganizationPermissionDto>>(token);
        return permissions!.Select(x => x.Code).ToArray();
    }

    private static async Task Status(Task<HttpResponseMessage> task, HttpStatusCode expected, string? code = null)
    {
        using var response = await task;
        response.StatusCode.Should().Be(expected);
        if (code is not null)
            (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(code);
    }

    private static async Task<int> Register(HttpClient client, CancellationToken token)
    {
        var email = $"rbac-lab-{Guid.NewGuid():N}@example.invalid";
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, Guid.NewGuid().ToString("N") + "Aa1!", "RBAC", "Fixture"), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static Task<long> CreateOrg(SqlConnection db, CancellationToken token) =>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name = $"RBAC-{Guid.NewGuid():N}" }, cancellationToken: token));

    private static async Task<long> SeedRole(SqlConnection db, long org, string name, string[] codes, CancellationToken token)
    {
        var role = await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,@name)",
            new { org, name }, cancellationToken: token));
        foreach (var code in codes)
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,@code)",
                new { org, role, code }, cancellationToken: token));
        return role;
    }

    private static Task<int> SeedMember(SqlConnection db, long org, int user, long role, CancellationToken token) =>
        db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationMemberships VALUES(@org,@user,1); INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role)",
            new { org, user, role }, cancellationToken: token));
}
