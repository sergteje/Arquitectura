using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Jobs;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Auth.Contracts;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Infrastructure.Jobs;
using Modules.LabRequests.Persistence;
using Modules.Notifications.Contracts;
using Modules.Notifications.Infrastructure.Jobs;
using ResulTus.Testing;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class OrganizationNotificationLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task InboxRechecksPersistedRecipientAndCurrentScopeAcrossDeliveryRetryAndRevocation()
    {
        var ct = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled", "false");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var owner = factory.CreateClient();
        using var actor = factory.CreateClient();
        using var foreign = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        var ownerId = await Register(owner, ct);
        var actorId = await Register(actor, ct);
        var foreignId = await Register(foreign, ct);
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(cs);
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(ct);
        long first = 0, second = 0;
        try
        {
            first = await CreateOrg(db, ct);
            second = await CreateOrg(db, ct);
            var ownerRole = await SeedMember(db, first, ownerId, ct);
            await SeedMember(db, first, actorId, ct);
            await SeedMember(db, second, ownerId, ct);
            await SeedMember(db, second, foreignId, ct);

            const string privateMarker = "fixture-inbox-private-subject-note";
            var created = await Create(owner, first, privateMarker, ct);
            using (var updated = await actor.PutAsJsonAsync(RequestRoute(first) + "/" + created.RequestId,
                new SaveLabRequestBody(privateMarker + " changed", privateMarker, ["Modified fixture"], created.Version), ct))
                updated.StatusCode.Should().Be(HttpStatusCode.OK);

            var initial = await ReadPage(owner, first, null, ct);
            initial.Items.Should().NotBeNull().And.BeEmpty();
            initial.NextBeforeId.Should().BeNull();
            initial.UnreadCount.Should().Be("0");
            await Status(anonymous.GetAsync(InboxRoute(first), ct), HttpStatusCode.Unauthorized);
            await Status(foreign.GetAsync(InboxRoute(first), ct), HttpStatusCode.NotFound, "ORGANIZATION_NOT_FOUND");
            await Status(owner.GetAsync(InboxRoute(first) + "?beforeId=01", ct), HttpStatusCode.BadRequest, "NOTIFICATION_INVALID");

            await using var scope = factory.Services.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<ILabRequestOutboxRepository>();
            var consumers = scope.ServiceProvider.GetServices<ILabRequestOutboxConsumer>().ToArray();
            var notification = consumers.Single(x => x.Name == LabNotificationOutboxConsumer.ReceiverName);
            var localReceipt = consumers.Single(x => x.Name == LabRequestLocalReceiptConsumer.ConsumerName);
            var claims = (await outbox.ClaimAsync(20, 120, ct)).ShouldSucceed();
            claims.Should().HaveCount(2);
            claims.Should().OnlyContain(x => x.OrganizationId == first && x.RecipientUserId == ownerId);

            var one = claims[0];
            // Only EventId+LeaseId enter the receiver procedure. The forged advisory projection
            // cannot select another tenant or recipient, nor a different request.
            var forged = one with { OrganizationId = second, RecipientUserId = actorId, RequestId = long.MaxValue };
            (await notification.ConsumeAsync(forged, ct)).IsSuccess.Should().BeTrue();
            await using (var duplicateScope = factory.Services.CreateAsyncScope())
            {
                var otherReceiver = duplicateScope.ServiceProvider.GetServices<ILabRequestOutboxConsumer>()
                    .Single(x => x.Name == LabNotificationOutboxConsumer.ReceiverName);
                (await otherReceiver.ConsumeAsync(one, ct)).IsSuccess.Should().BeTrue();
            }
            (await notification.ConsumeAsync(one with { LeaseId = Guid.NewGuid() }, ct))
                .ShouldFail().Code.Should().Be("LAB_OUTBOX_LEASE_LOST");
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationNotifications
                WHERE OrganizationId=@org AND RecipientUserId=@ownerId AND EventId=@eventId
                """, new { org=first, ownerId, eventId=one.EventId }, cancellationToken:ct))).Should().Be(1);

            var two = claims[1];
            // Real same-event concurrency: each receiver has its own scope/connection;
            // both succeed, exactly one durable row/receipt exists.
            await using (var competingScope = factory.Services.CreateAsyncScope())
            {
                var competing = competingScope.ServiceProvider.GetServices<ILabRequestOutboxConsumer>()
                    .Single(x => x.Name == LabNotificationOutboxConsumer.ReceiverName);
                var deliveries = await Task.WhenAll(notification.ConsumeAsync(two, ct), competing.ConsumeAsync(two, ct));
                deliveries.Should().OnlyContain(x => x.IsSuccess);
            }
            foreach (var claim in claims)
            {
                (await localReceipt.ConsumeAsync(claim, ct)).IsSuccess.Should().BeTrue();
                (await outbox.CompleteAsync(claim.EventId, claim.LeaseId, ct)).ShouldSucceed().Should().BeTrue();
            }

            var page = await ReadPage(owner, first, null, ct, limit: 1);
            page.Items.Should().ContainSingle();
            page.NextBeforeId.Should().Be(page.Items[0].NotificationId);
            page.UnreadCount.Should().Be("2");
            var later = await ReadPage(owner, first, page.NextBeforeId, ct, limit: 1);
            later.Items.Should().ContainSingle();
            long.Parse(later.Items[0].NotificationId, CultureInfo.InvariantCulture)
                .Should().BeLessThan(long.Parse(page.Items[0].NotificationId, CultureInfo.InvariantCulture));
            later.NextBeforeId.Should().BeNull();
            later.UnreadCount.Should().Be("2");
            page.Items[0].RequestId.Should().Be(created.RequestId);
            page.Items[0].IsRead.Should().BeFalse();
            var raw = await owner.GetStringAsync(InboxRoute(first), ct);
            raw.Should().NotContain(privateMarker).And.NotContain("actorUserId").And.NotContain("eventId").And.NotContain("correlationId");
            (await ReadPage(actor, first, null, ct)).Items.Should().BeEmpty();
            (await ReadPage(owner, second, null, ct)).Items.Should().BeEmpty();

            var markPath = "/" + page.Items[0].NotificationId + "/read";
            await Status(actor.PutAsync(InboxRoute(first) + markPath, null, ct), HttpStatusCode.NotFound, "NOTIFICATION_NOT_FOUND");
            await Status(owner.PutAsync(InboxRoute(second) + markPath, null, ct), HttpStatusCode.NotFound, "NOTIFICATION_NOT_FOUND");
            await Status(owner.PutAsync(InboxRoute(first) + markPath, null, ct), HttpStatusCode.NoContent);
            var markId = long.Parse(page.Items[0].NotificationId, CultureInfo.InvariantCulture);
            var readAt = await db.QuerySingleAsync<DateTime>(new CommandDefinition("""
                SELECT ReadAtUtc FROM dbo.OrganizationNotifications WHERE OrganizationId=@org AND NotificationId=@id
                """, new { org=first, id=markId }, cancellationToken:ct));
            await Status(owner.PutAsync(InboxRoute(first) + markPath, null, ct), HttpStatusCode.NoContent);
            (await db.QuerySingleAsync<DateTime>(new CommandDefinition("""
                SELECT ReadAtUtc FROM dbo.OrganizationNotifications WHERE OrganizationId=@org AND NotificationId=@id
                """, new { org=first, id=markId }, cancellationToken:ct))).Should().Be(readAt);
            (await ReadPage(owner, first, null, ct)).UnreadCount.Should().Be("1");

            // A new event can be skipped due to a current revocation. A later grant never
            // makes the durable skip replay into a notification.
            await Create(owner, first, "Skipped fixture", ct);
            var skipped = (await outbox.ClaimAsync(1, 120, ct)).ShouldSucceed().Single();
            await using (var held = (SqlTransaction)await db.BeginTransactionAsync(ct))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition(
                    "SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@org", new { org=first }, held, cancellationToken:ct));
                var pending = notification.ConsumeAsync(skipped, ct);
                await using var observation = new SqlConnection(cs);
                await observation.OpenAsync(ct);
                var blocked = await ObserveBlockedReceiver(observation, db.ServerProcessId, skipped.EventId, ct);
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode=@code
                    """, new { org=first, role=ownerRole, code=ReadOwnNotifications }, held, cancellationToken:ct));
                await held.CommitAsync(ct);
                (await pending).IsSuccess.Should().BeTrue();
                blocked.Should().BeTrue("the receiver must read current grants after waiting on the RBAC org lock");
            }
            await Status(owner.GetAsync(InboxRoute(first), ct), HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
            await SetGrant(db, first, ownerRole, ReadOwnNotifications, true, ct);
            (await notification.ConsumeAsync(skipped, ct)).IsSuccess.Should().BeTrue();
            (await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT Outcome FROM dbo.OrganizationNotificationReceipts WHERE EventId=@id
                """, new { id=skipped.EventId }, cancellationToken:ct))).Should().Be("skipped");
            (await ReadPage(owner, first, null, ct)).Items.Should().HaveCount(2);
            (await localReceipt.ConsumeAsync(skipped, ct)).IsSuccess.Should().BeTrue();
            (await outbox.CompleteAsync(skipped.EventId, skipped.LeaseId, ct)).ShouldSucceed().Should().BeTrue();

            // A separate active recipient's Users lock can hold the grant read until
            // the lease expires. No stale timestamp may authorize an inbox effect.
            await Create(owner, first, "Expiry while blocked", ct);
            var stale = (await outbox.ClaimAsync(1, 120, ct)).ShouldSucceed().Single();
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.LabRequestOutbox SET LeaseUntilUtc=DATEADD(SECOND,8,SYSUTCDATETIME()) WHERE EventId=@id
                """, new { id=stale.EventId }, cancellationToken:ct));
            await using (var held = (SqlTransaction)await db.BeginTransactionAsync(ct))
            {
                await db.QuerySingleAsync<int>(new CommandDefinition(
                    "SELECT Id FROM dbo.Users WITH (XLOCK,ROWLOCK,HOLDLOCK) WHERE Id=@id",
                    new { id=ownerId }, held, cancellationToken:ct));
                var pending = notification.ConsumeAsync(stale, ct);
                await using var observation = new SqlConnection(cs);
                await observation.OpenAsync(ct);
                var blocked = await ObserveBlockedReceiver(observation, db.ServerProcessId, stale.EventId, ct);
                var expiredAtRelease = false;
                for (var attempt=0; attempt<250; attempt++)
                {
                    expiredAtRelease = await observation.QuerySingleAsync<bool>(new CommandDefinition("""
                        SELECT CAST(CASE WHEN LeaseUntilUtc<=SYSUTCDATETIME() THEN 1 ELSE 0 END AS BIT)
                        FROM dbo.LabRequestOutbox WHERE EventId=@id
                        """, new { id=stale.EventId }, cancellationToken:ct));
                    if (expiredAtRelease) break;
                    await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
                }
                await held.CommitAsync(ct);
                (await pending).ShouldFail().Code.Should().Be("LAB_OUTBOX_LEASE_LOST");
                blocked.Should().BeTrue("the receiver must be waiting on the live account lock");
                expiredAtRelease.Should().BeTrue("release must be after the database lease deadline");
            }
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.OrganizationNotificationReceipts WHERE EventId=@id
                """, new { id=stale.EventId }, cancellationToken:ct))).Should().Be(0);
            var replacement = (await outbox.ClaimAsync(1, 120, ct)).ShouldSucceed().Single();
            replacement.EventId.Should().Be(stale.EventId);
            replacement.LeaseId.Should().NotBe(stale.LeaseId);
            (await notification.ConsumeAsync(replacement, ct)).IsSuccess.Should().BeTrue();
            (await localReceipt.ConsumeAsync(replacement, ct)).IsSuccess.Should().BeTrue();
            (await outbox.CompleteAsync(replacement.EventId, replacement.LeaseId, ct)).ShouldSucceed().Should().BeTrue();

            // Independently exercise the actual worker with both configured consumers.
            await Create(owner, second, "Worker and second organization", ct);
            using var worker = new LabRequestOutboxWorker(factory.Services.GetRequiredService<IServiceScopeFactory>(),
                TimeProvider.System, NullLogger<LabRequestOutboxWorker>.Instance);
            (await worker.DispatchAsync(ct)).IsSuccess.Should().BeTrue();
            (await ReadPage(owner, second, null, ct)).Items.Should().ContainSingle();
            (await ReadPage(foreign, second, null, ct)).Items.Should().BeEmpty();

            // Own-only request scope suffices for one's own inbox; loss of all source
            // read grants is an explicit denial, despite the notification grant remaining.
            await SetGrant(db, first, ownerRole, ReadOwnRequests, true, ct);
            await SetGrant(db, first, ownerRole, ReadRequests, false, ct);
            (await ReadPage(owner, first, null, ct)).Items.Should().HaveCount(3);
            await SetGrant(db, first, ownerRole, ReadOwnRequests, false, ct);
            await Status(owner.GetAsync(InboxRoute(first), ct), HttpStatusCode.Forbidden, "ORGANIZATION_FORBIDDEN");
        }
        finally
        {
            foreach (var org in new[] { first, second }.Where(x => x > 0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@org;
                    DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRbacAudit WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """, new { org }, cancellationToken:ct));
        }
    }

    private static async Task<bool> ObserveBlockedReceiver(SqlConnection observation, int blocker, Guid eventId, CancellationToken ct)
    {
        for (var attempt=0; attempt<100; attempt++)
        {
            var blocked = await observation.QuerySingleAsync<bool>(new CommandDefinition("""
                SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.LabRequestOutbox
                    WHERE EventId=@eventId AND LeaseUntilUtc>SYSUTCDATETIME()) AND EXISTS(SELECT 1 FROM sys.dm_exec_requests r
                    CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
                    WHERE r.blocking_session_id=@blocker
                    AND t.objectid=OBJECT_ID('dbo.sp_OrganizationNotifications_ConsumeRequestEvent'))
                    THEN 1 ELSE 0 END AS BIT)
                """, new { blocker, eventId }, cancellationToken:ct));
            if (blocked) return true;
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }
        return false;
    }

    private static string InboxRoute(long org) => $"/api/organizations/{org}/notifications";
    private static string RequestRoute(long org) => $"/api/organizations/{org}/lab-requests";

    private static async Task<OrganizationNotificationPageDto> ReadPage(HttpClient client, long org, string? before, CancellationToken ct, int limit=30)
    {
        using var response = await client.GetAsync(InboxRoute(org) + $"?limit={limit}" + (before is null ? "" : "&beforeId=" + before), ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        return (await response.Content.ReadFromJsonAsync<OrganizationNotificationPageDto>(ct))!;
    }

    private static async Task Status(Task<HttpResponseMessage> pending, HttpStatusCode status, string? code=null)
    {
        using var response = await pending;
        response.StatusCode.Should().Be(status);
        if (code is not null) (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(code);
    }

    private static async Task<LabRequestDto> Create(HttpClient client, long org, string marker, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync(RequestRoute(org), new SaveLabRequestBody(marker, marker, ["Fixture"]), ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<LabRequestDto>(ct))!;
    }

    private static async Task<int> Register(HttpClient client, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"inbox-fixture-{Guid.NewGuid():N}@example.invalid", Guid.NewGuid().ToString("N")+"Aa1!", "Inbox","Fixture"), ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(ct))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static Task<long> CreateOrg(SqlConnection db, CancellationToken ct) =>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name=$"Inbox fixture {Guid.NewGuid():N}" }, cancellationToken:ct));

    private static async Task<long> SeedMember(SqlConnection db, long org, int user, CancellationToken ct)
    {
        var role = await db.QuerySingleAsync<long>(new CommandDefinition("""
            INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,@name)
            """, new { org, name=$"Inbox fixture {user}" }, cancellationToken:ct));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            VALUES(@org,@role,'requests.read'),(@org,@role,'requests.notes.read'),(@org,@role,'requests.write'),
                  (@org,@role,'notifications.read.own');
            """, new { org,user,role }, cancellationToken:ct));
        return role;
    }

    private static async Task SetGrant(SqlConnection db, long org, long role, string code, bool grant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await db.BeginTransactionAsync(ct);
        await db.QuerySingleAsync<long>(new CommandDefinition(
            "SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@org", new { org }, tx, cancellationToken:ct));
        if (grant)
            await db.ExecuteAsync(new CommandDefinition(
                "INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@org,@role,@code)",
                new { org,role,code }, tx, cancellationToken:ct));
        else
            await db.ExecuteAsync(new CommandDefinition(
                "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode=@code",
                new { org,role,code }, tx, cancellationToken:ct));
        await tx.CommitAsync(ct);
    }
}
