using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth;
using Modules.Organizations.Contracts;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

public sealed class OrganizationInvitationLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task InvitationsAreBoundOneTimeScopedAndRecheckedAtomically()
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
        using var d = factory.CreateClient();
        using var recovery = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        var aId = await Register(a, token);
        var bId = await Register(b, token);
        var cId = await Register(c, token);
        var dId = await Register(d, token);
        var recoveryId = await Register(recovery, token);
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
            var recoveryAdmin = await SeedRole(db, first, "Recovery admin", [ManageRoles, ManageMembers, ReadRequests], token);
            var secondAdmin = await SeedRole(db, second, "Admin", [ManageRoles, ManageMembers, ReadRequests], token);
            var reader = await SeedRole(db, first, "Reader", [ReadRequests], token);
            var elevated = await SeedRole(db, first, "Approval", [ApproveRequests], token);
            await SeedMember(db, first, aId, firstAdmin, token);
            await SeedMember(db, first, recoveryId, recoveryAdmin, token);
            await SeedMember(db, second, bId, secondAdmin, token);

            (await c.GetFromJsonAsync<List<OrganizationMembershipDto>>("/api/organizations", token)).Should().BeEmpty();
            await Status(anonymous.GetAsync(Path(first), token), HttpStatusCode.Unauthorized);
            await Status(b.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(cId, []), token),
                HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(a.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(cId, [secondAdmin.ToString()]), token),
                HttpStatusCode.NotFound, "ORGANIZATION_RBAC_TARGET_NOT_FOUND");
            await Status(a.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(cId, [elevated.ToString()]), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(a.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(aId, []), token),
                HttpStatusCode.BadRequest, "ORGANIZATION_INVITATION_INVALID");

            // Issuing never discloses global account existence or activation state.
            var nonexistent = await Issue(a, first, int.MaxValue, [], token);
            await Revoke(a, first, nonexistent.InvitationId, token);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.Users SET IsActive=0 WHERE Id=@id",
                new { id = dId }, cancellationToken: token));
            var inactive = await Issue(a, first, dId, [], token);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.Users SET IsActive=1 WHERE Id=@id",
                new { id = dId }, cancellationToken: token));
            await Status(d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(inactive.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
            await Revoke(a, first, inactive.InvitationId, token);

            // Reserve a fictitious ID, remove the placeholder account, issue while nonexistent,
            // then create a real active fixture account with that ID. A signed future account
            // must not turn a guessed target into an admission grant.
            var futureEmail = $"invite-future-{Guid.NewGuid():N}@example.invalid";
            var futurePassword = Guid.NewGuid().ToString("N") + "Aa1!";
            var futureId = await db.QuerySingleAsync<int>(new CommandDefinition("""
                INSERT dbo.Users(Email,PasswordHash,FirstName,LastName,EmailConfirmed,IsActive)
                OUTPUT INSERTED.Id VALUES(@email,'fixture-placeholder','Future','Fixture',1,1)
                """, new { email = futureEmail }, cancellationToken: token));
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.Users WHERE Id=@id",
                new { id = futureId }, cancellationToken: token));
            var futureInvitation = await Issue(a, first, futureId, [reader.ToString()], token);
            await db.ExecuteAsync(new CommandDefinition("SET IDENTITY_INSERT dbo.Users ON", cancellationToken: token));
            try
            {
                await db.ExecuteAsync(new CommandDefinition("""
                    INSERT dbo.Users(Id,Email,PasswordHash,FirstName,LastName,EmailConfirmed,IsActive)
                    VALUES(@id,@email,@hash,'Future','Fixture',1,1)
                    """, new { id = futureId, email = futureEmail, hash = PasswordHasher.Hash(futurePassword) }, cancellationToken: token));
            }
            finally
            {
                await db.ExecuteAsync(new CommandDefinition("SET IDENTITY_INSERT dbo.Users OFF", cancellationToken: token));
            }
            using (var future = factory.CreateClient())
            {
                using var login = await future.PostAsJsonAsync("/api/auth/login", new LoginRequest(futureEmail, futurePassword), token);
                login.StatusCode.Should().Be(HttpStatusCode.OK);
                var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(token))!;
                auth.User.Id.Should().Be(futureId);
                future.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
                await Status(future.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(futureInvitation.Token), token),
                    HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
                (await future.GetFromJsonAsync<List<OrganizationMembershipDto>>("/api/organizations", token)).Should().BeEmpty();
            }
            await Revoke(a, first, futureInvitation.InvitationId, token);

            var admission = await Issue(a, first, cId, [reader.ToString()], token);
            admission.ExpiresAtUtc.Should().BeAfter(DateTimeOffset.UtcNow.AddHours(23));
            admission.ExpiresAtUtc.Should().BeBefore(DateTimeOffset.UtcNow.AddHours(25));
            var hash = await db.QuerySingleAsync<byte[]>(new CommandDefinition(
                "SELECT TokenHash FROM dbo.OrganizationInvitations WHERE OrganizationId=@org AND InvitationId=@id",
                new { org = first, id = long.Parse(admission.InvitationId, System.Globalization.CultureInfo.InvariantCulture) }, cancellationToken: token));
            Assert.True(CryptographicOperations.FixedTimeEquals(hash,
                SHA256.HashData(Encoding.UTF8.GetBytes("organization-invitation:v1:" + admission.Token))),
                "SQL must persist the purpose-bound hash, not the secret.");

            await Status(anonymous.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(admission.Token), token),
                HttpStatusCode.Unauthorized);
            await Status(d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(admission.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
            await Status(c.PostAsJsonAsync(AcceptPath(second), new AcceptOrganizationInvitationRequest(admission.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
            await Status(c.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest("malformed"), token),
                HttpStatusCode.BadRequest, "ORGANIZATION_INVITATION_INVALID");

            // Two simultaneous consumers of the same secret and signed target: only one can join.
            var consumed = await Task.WhenAll(
                c.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(admission.Token), token),
                c.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(admission.Token), token));
            try
            {
                consumed.Select(x => x.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.NotFound]);
                var accepted = await consumed.Single(x => x.StatusCode == HttpStatusCode.OK).Content
                    .ReadFromJsonAsync<OrganizationContextDto>(token);
                accepted!.OrganizationId.Should().Be(first.ToString());
            }
            finally
            {
                foreach (var response in consumed) response.Dispose();
            }
            (await c.GetFromJsonAsync<List<OrganizationPermissionDto>>($"/api/organizations/{first}/permissions", token))!
                .Select(x => x.Code).Should().Equal(ReadRequests);
            await Status(c.GetAsync($"/api/organizations/{second}/permissions", token), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(c.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(dId, []), token),
                HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await Status(a.PostAsJsonAsync(Path(first), new IssueOrganizationInvitationRequest(cId, []), token),
                HttpStatusCode.Conflict, "ORGANIZATION_MEMBER_ALREADY_EXISTS");

            var revoked = await Issue(a, first, dId, [reader.ToString()], token);
            await Revoke(a, first, revoked.InvitationId, token);
            await Status(d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(revoked.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");

            var expired = await Issue(a, first, dId, [reader.ToString()], token);
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.OrganizationInvitations SET CreatedAtUtc=DATEADD(HOUR,-25,SYSUTCDATETIME()),
                    ExpiresAtUtc=DATEADD(HOUR,-1,SYSUTCDATETIME())
                WHERE OrganizationId=@org AND InvitationId=@id
                """, new { org = first, id = long.Parse(expired.InvitationId, System.Globalization.CultureInfo.InvariantCulture) },
                cancellationToken: token));
            await Status(d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(expired.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");

            // The organization lock alone does not serialize independent account-row locks.
            // Observe acceptance blocked inside its procedure on an active signed target before
            // expiry, hold that lock through the SQL clock deadline, then verify all effects roll back.
            var expiresWhileBlocked = await Issue(a, first, dId, [reader.ToString()], token);
            var blockedInvitationId = long.Parse(expiresWhileBlocked.InvitationId, System.Globalization.CultureInfo.InvariantCulture);
            await AssertExpiresWhileAccountLocked(db, cs, first, blockedInvitationId, dId,
                "dbo.sp_Organization_AcceptInvitation",
                () => d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(expiresWhileBlocked.Token), token), token);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationInvitations
                WHERE OrganizationId=@org AND InvitationId=@id AND ConsumedAtUtc IS NULL
                """, new { org = first, id = blockedInvitationId }, cancellationToken: token))).Should().Be(1);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationMemberships WHERE OrganizationId=@org AND UserId=@id
                """, new { org = first, id = dId }, cancellationToken: token))).Should().Be(0);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationRbacAudit
                WHERE OrganizationId=@org AND ActionCode='invitation.accept' AND TargetId=@id
                """, new { org = first, id = blockedInvitationId }, cancellationToken: token))).Should().Be(0);

            // Revocation also applies only to pending invitations. A blocked issuer-account
            // read must not change the state or write an audit once the deadline has passed.
            var revokeExpiresWhileBlocked = await Issue(a, first, dId, [reader.ToString()], token);
            var revokeBlockedId = long.Parse(revokeExpiresWhileBlocked.InvitationId, System.Globalization.CultureInfo.InvariantCulture);
            await AssertExpiresWhileAccountLocked(db, cs, first, revokeBlockedId, aId,
                "dbo.sp_Organization_RevokeInvitation",
                () => a.DeleteAsync($"{Path(first)}/{revokeExpiresWhileBlocked.InvitationId}", token), token);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationInvitations
                WHERE OrganizationId=@org AND InvitationId=@id AND RevokedAtUtc IS NULL AND ConsumedAtUtc IS NULL
                """, new { org=first, id=revokeBlockedId }, cancellationToken: token))).Should().Be(1);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationRbacAudit
                WHERE OrganizationId=@org AND ActionCode='invitation.revoke' AND TargetId=@id
                """, new { org=first, id=revokeBlockedId }, cancellationToken: token))).Should().Be(0);

            // A role edited after issuance must never silently expand that invitation,
            // even when the issuer still holds the newly added permission.
            var altered = await Issue(a, first, dId, [reader.ToString()], token);
            await Status(a.PutAsJsonAsync($"/api/organizations/{first}/roles/{reader}",
                new SetOrganizationRoleRequest("Reader", [ReadRequests, ManageMembers]), token), HttpStatusCode.OK);
            await Status(d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(altered.Token), token),
                HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
            await Revoke(a, first, altered.InvitationId, token);
            await Status(a.PutAsJsonAsync($"/api/organizations/{first}/roles/{reader}",
                new SetOrganizationRoleRequest("Reader", [ReadRequests]), token), HttpStatusCode.OK);

            var racing = await Issue(a, first, dId, [reader.ToString()], token);
            await using (var transaction = (SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition(
                    "SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@org",
                    new { org = first }, transaction, cancellationToken: token));
                var pending = d.PostAsJsonAsync(AcceptPath(first), new AcceptOrganizationInvitationRequest(racing.Token), token);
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
                // Independent trusted fixture administrator remains active; only the issuer's grant is revoked.
                await db.ExecuteAsync(new CommandDefinition(
                    "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode=@code",
                    new { org = first, role = firstAdmin, code = ManageMembers }, transaction, cancellationToken: token));
                await transaction.CommitAsync(token);
                await Status(pending, HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
                blocked.Should().BeTrue("the acceptance must have reached the organization lock");
            }

            await Revoke(recovery, first, racing.InvitationId, token);
            (await d.GetFromJsonAsync<List<OrganizationMembershipDto>>("/api/organizations", token)).Should().BeEmpty();
            using var list = await recovery.GetAsync(Path(first), token);
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await list.Content.ReadAsStringAsync(token);
            Assert.False(body.Contains(admission.Token, StringComparison.Ordinal)
                || body.Contains(racing.Token, StringComparison.Ordinal)
                || body.Contains("tokenHash", StringComparison.OrdinalIgnoreCase)
                || body.Contains("targetEligible", StringComparison.OrdinalIgnoreCase), "Invitation list exposed private material.");
            var invitations = (await list.Content.ReadFromJsonAsync<List<OrganizationInvitationDto>>(token))!;
            invitations.Single(x => x.InvitationId == admission.InvitationId).State.Should().Be("consumed");
            invitations.Single(x => x.InvitationId == revoked.InvitationId).State.Should().Be("revoked");
            invitations.Single(x => x.InvitationId == expired.InvitationId).State.Should().Be("expired");
            invitations.Single(x => x.InvitationId == nonexistent.InvitationId).Roles.Should().NotBeNull().And.BeEmpty();

            // Empty arrays are a stable API contract, not missing or null JSON.
            var emptyRole = await SeedRole(db, first, "Empty permission role", [], token);
            var allRoles = (await recovery.GetFromJsonAsync<List<OrganizationRoleDto>>($"/api/organizations/{first}/roles", token))!;
            allRoles.Single(x => x.RoleId == emptyRole.ToString()).Permissions.Should().NotBeNull().And.BeEmpty();
            await Status(recovery.PutAsJsonAsync($"/api/organizations/{first}/members/{cId}",
                new SetOrganizationMemberRequest(false, []), token), HttpStatusCode.NoContent);
            var allMembers = (await recovery.GetFromJsonAsync<List<OrganizationMemberDto>>($"/api/organizations/{first}/members", token))!;
            var inactiveMembership = allMembers.Single(x => x.UserId == cId);
            inactiveMembership.IsActive.Should().BeFalse();
            inactiveMembership.Roles.Should().NotBeNull().And.BeEmpty();
            // The orthogonal #155 read-own and Notes grants extend the original ten-code
            // catalog. A fully authorized fixture administrator can explicitly assign all 15.
            string[] allCodes = [ManageRoles, ManageMembers, ReadRequests, ReadOwnRequests, ReadRequestNotes, ManageRequestCustomFields,
                WriteRequests, ApproveRequests, ExecuteRequests, ReadDocuments, WriteDocuments, DeleteDocuments, ReadJobs, ManageJobs, ReadOwnNotifications];
            var fixtureFullRole = await SeedRole(db, first, "Trusted full catalog fixture", allCodes, token);
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) VALUES(@org,@user,@role)
                """, new { org=first, user=recoveryId, role=fixtureFullRole }, cancellationToken: token));
            using (var complete = await recovery.PostAsJsonAsync($"/api/organizations/{first}/roles",
                new SetOrganizationRoleRequest("Complete catalog", allCodes.Select(code => (string?)code).ToList()), token))
            {
                complete.StatusCode.Should().Be(HttpStatusCode.Created);
                var created = (await complete.Content.ReadFromJsonAsync<OrganizationRoleRefDto>(token))!;
                var refreshed = (await recovery.GetFromJsonAsync<List<OrganizationRoleDto>>($"/api/organizations/{first}/roles", token))!;
                refreshed.Single(x => x.RoleId == created.RoleId).Permissions.Select(x => x.Code).Should().BeEquivalentTo(allCodes);
            }
            (await db.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.OrganizationRbacAudit WHERE OrganizationId=@org AND ActionCode='invitation.accept'",
                new { org = first }, cancellationToken: token))).Should().Be(1);
            (await db.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.OrganizationMemberships WHERE OrganizationId=@org AND UserId=@id",
                new { org = first, id = dId }, cancellationToken: token))).Should().Be(0);
        }
        finally
        {
            foreach (var org in new[] { first, second }.Where(x => x > 0))
            {
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationInvitationPermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationInvitationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationInvitations WHERE OrganizationId=@org;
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

    private static async Task AssertExpiresWhileAccountLocked(SqlConnection db, string cs, long org,
        long invitationId, int lockedUserId, string procedure, Func<Task<HttpResponseMessage>> send, CancellationToken token)
    {
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.OrganizationInvitations
            SET CreatedAtUtc=DATEADD(HOUR,-24,SYSUTCDATETIME()),
                ExpiresAtUtc=DATEADD(SECOND,8,SYSUTCDATETIME())
            WHERE OrganizationId=@org AND InvitationId=@id
            """, new { org, id = invitationId }, cancellationToken: token));
        await using (var transaction = (SqlTransaction)await db.BeginTransactionAsync(token))
        {
            await db.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT Id FROM dbo.Users WITH (XLOCK,ROWLOCK,HOLDLOCK) WHERE Id=@id",
                new { id = lockedUserId }, transaction, cancellationToken: token));
            var pending = send();
            await using var observation = new SqlConnection(cs);
            await observation.OpenAsync(token);
            var blockedBeforeExpiry = false;
            for (var attempt = 0; attempt < 100; attempt++)
            {
                blockedBeforeExpiry = await observation.QuerySingleAsync<bool>(new CommandDefinition("""
                    SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.OrganizationInvitations
                        WHERE OrganizationId=@org AND InvitationId=@id AND ExpiresAtUtc>SYSUTCDATETIME()) AND EXISTS (
                        SELECT 1 FROM sys.dm_exec_requests r
                        CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
                        WHERE r.blocking_session_id=@blocker
                          AND t.objectid=OBJECT_ID(@procedure)) THEN 1 ELSE 0 END AS BIT)
                    """, new { org, id=invitationId, blocker = db.ServerProcessId, procedure }, cancellationToken: token));
                if (blockedBeforeExpiry) break;
                await Task.Delay(TimeSpan.FromMilliseconds(50), token);
            }
            var expiredAtRelease = false;
            for (var attempt = 0; attempt < 250; attempt++)
            {
                expiredAtRelease = await observation.QuerySingleAsync<bool>(new CommandDefinition("""
                    SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.OrganizationInvitations
                        WHERE OrganizationId=@org AND InvitationId=@id AND ExpiresAtUtc<=SYSUTCDATETIME())
                        THEN 1 ELSE 0 END AS BIT)
                    """, new { org, id=invitationId }, cancellationToken: token));
                if (expiredAtRelease) break;
                await Task.Delay(TimeSpan.FromMilliseconds(50), token);
            }
            await transaction.CommitAsync(token);
            await Status(pending, HttpStatusCode.NotFound, "ORGANIZATION_INVITATION_NOT_FOUND");
            blockedBeforeExpiry.Should().BeTrue("the actual procedure must have reached its account lock before expiry");
            expiredAtRelease.Should().BeTrue("the account lock must remain held through the database deadline");
        }
    }

    private static string Path(long org) => $"/api/organizations/{org}/invitations";
    private static string AcceptPath(long org) => Path(org) + "/accept";

    private static async Task<OrganizationInvitationIssuedDto> Issue(
        HttpClient client, long org, int targetUserId, List<string?> roleIds, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync(Path(org), new IssueOrganizationInvitationRequest(targetUserId, roleIds), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        var invitation = (await response.Content.ReadFromJsonAsync<OrganizationInvitationIssuedDto>(token))!;
        Assert.True(invitation.Token.Length == 64, "Invitation must have 256 bits of opaque entropy.");
        Assert.False((await response.Content.ReadAsStringAsync(token)).Contains("targetEligible", StringComparison.OrdinalIgnoreCase),
            "Issuance must not expose internal target eligibility.");
        invitation.OrganizationId.Should().Be(org.ToString());
        Assert.False(response.Headers.Location!.ToString().Contains(invitation.Token, StringComparison.Ordinal),
            "Invitation secret must never enter a URL.");
        return invitation;
    }

    private static Task Revoke(HttpClient client, long org, string invitationId, CancellationToken token) =>
        Status(client.DeleteAsync($"{Path(org)}/{invitationId}", token), HttpStatusCode.NoContent);

    private static async Task Status(Task<HttpResponseMessage> task, HttpStatusCode expected, string? code = null)
    {
        using var response = await task;
        response.StatusCode.Should().Be(expected);
        if (code is not null)
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(body.Contains(code, StringComparison.Ordinal), "Unexpected problem code.");
        }
    }

    private static async Task<int> Register(HttpClient client, CancellationToken token)
    {
        var email = $"invite-lab-{Guid.NewGuid():N}@example.invalid";
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, Guid.NewGuid().ToString("N") + "Aa1!", "Invitation", "Fixture"), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static Task<long> CreateOrg(SqlConnection db, CancellationToken token) =>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name = $"INV-{Guid.NewGuid():N}" }, cancellationToken: token));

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
