using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Exercise the actual private upload, authorization, preview and single SQL commit boundary.</summary>
[Collection("LabRequestOutboxIsolation")]
public sealed class LabRequestImportLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task PrivateImportIsScopedImmutableAtomicAndIdempotent()
    {
        var token = TestContext.Current.CancellationToken;
        using var traceProbe=new OutboxTraceProbe();
        var storage = Path.Combine(Path.GetTempPath(), "arquitectura-import-live-" + Guid.NewGuid().ToString("N"));
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var db = new SqlConnection(connectionString);
        await db.OpenAsync(token);
        long orgA = 0, orgB = 0;
        var trigger = "TR_LabImportFixture_" + Guid.NewGuid().ToString("N");

        try
        {
            using var root = new WebApplicationFactory<global::Program>();
            using var factory = root.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("Documents:Enabled", "true");
                builder.UseSetting("LabRequests:Outbox:Enabled","false");
                builder.UseSetting("Documents:Storage:RootDirectory", storage);
                builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
                builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
                builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
                builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
            });
            using var a = factory.CreateClient();
            using var b = factory.CreateClient();
            using var anonymous = factory.CreateClient();
            var actorA = await Register(a, token);
            var actorB = await Register(b, token);

            (orgA, var roleA) = await SeedOrganization(db, actorA, token);
            (orgB, _) = await SeedOrganization(db, actorB, token);
            // Both actors may use organization A; only the private document owner may import its source.
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationMemberships VALUES(@orgA,@actorB,1);
                INSERT dbo.OrganizationMembershipRoles VALUES(@orgA,@actorB,@roleA);
                """, new { orgA, actorB, roleA }, cancellationToken: token));

            var doc = await Upload(a, orgA, "Subject,Notes,Line\r\nFirst,Note,First line\r\nSecond,,Block second", token);
            await Status(anonymous.PostAsync(PreviewRoute(orgA, doc), null, token), HttpStatusCode.Unauthorized, token);
            await Status(b.PostAsync(PreviewRoute(orgA, doc), null, token), HttpStatusCode.NotFound, token);
            await Status(b.PostAsync(PreviewRoute(orgB, doc), null, token), HttpStatusCode.NotFound, token);
            await Status(a.PostAsync(CommitRoute(orgA, doc), null, token), HttpStatusCode.NotFound, token, "LAB_IMPORT_NOT_AVAILABLE");

            var preview = await Preview(a, orgA, doc, token);
            preview.PreviewId.Should().Be(doc);
            preview.CanCommit.Should().BeTrue();
            preview.Rows.Select(row => row.Subject).Should().Equal("First", "Second");
            preview.Rows.Select(row => row.Line).Should().Equal("First line", "Block second");
            preview.Rows.Should().OnlyContain(row => row.Issues.Count == 0);
            preview.CommittedCount.Should().BeNull();
            (await CountRequests(db, orgA, token)).Should().Be(0);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.LabRequestImportPreviews p JOIN dbo.PrivateDocuments d ON d.Id=p.PreviewId
                WHERE p.PreviewId=@doc AND p.OrganizationId=@orgA AND p.OwnerUserId=@actorA
                    AND p.SourceSha256=d.Sha256 AND p.DataRowCount=2 AND p.HasErrors=0 AND p.CommittedAt IS NULL
                """, new { doc, orgA, actorA }, cancellationToken: token))).Should().Be(1);

            // Repreview returns the persisted immutable snapshot rather than creating another commit identity.
            var repeated = await Preview(a, orgA, doc, token);
            repeated.Should().BeEquivalentTo(preview);
            await Status(b.PostAsync(CommitRoute(orgA, doc), null, token), HttpStatusCode.NotFound, token);

            // Revocation between preview and commit must be enforced inside SQL, not from stale authorization.
            await SetWritePermission(db, orgA, roleA, false, token);
            await Status(a.PostAsync(CommitRoute(orgA, doc), null, token), HttpStatusCode.Forbidden, token, "ORGANIZATION_FORBIDDEN");
            (await CountRequests(db, orgA, token)).Should().Be(0);
            await SetWritePermission(db, orgA, roleA, true, token);

            // Independent Notes permission is required even if broad read/write remain valid.
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='requests.notes.read'",
                new { orgA,roleA },cancellationToken:token));
            await Status(a.PostAsync(PreviewRoute(orgA,doc),null,token),HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");
            await Status(a.PostAsync(CommitRoute(orgA,doc),null,token),HttpStatusCode.Forbidden,token,"ORGANIZATION_FORBIDDEN");
            (await CountRequests(db,orgA,token)).Should().Be(0);
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@orgA,@roleA,'requests.notes.read')",
                new { orgA,roleA },cancellationToken:token));

            // The company feature flag is checked in the same SQL transaction as confirmation.
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationSettings(OrganizationId,ImportEnabled) VALUES(@orgA,0)",
                new { orgA }, cancellationToken: token));
            var malformedDisabled = await Upload(a, orgA, "Wrong,Notes,Line\nA,,B", token);
            await Status(a.PostAsync(PreviewRoute(orgA,malformedDisabled),null,token),HttpStatusCode.Conflict,token,"LAB_IMPORT_DISABLED");
            await Status(a.PostAsync(PreviewRoute(orgA,doc),null,token),HttpStatusCode.Conflict,token,"LAB_IMPORT_DISABLED");
            await Status(a.PostAsync(CommitRoute(orgA,doc),null,token),HttpStatusCode.Conflict,token,"LAB_IMPORT_DISABLED");
            (await CountRequests(db,orgA,token)).Should().Be(0);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationSettings SET ImportEnabled=1 WHERE OrganizationId=@orgA AND BranchId IS NULL",
                new { orgA }, cancellationToken: token));

            // Schema may change after preview. A fixed template cannot supply
            // newly required values, and must not create invalid requests.
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@orgA,@roleA,'requests.customFields.manage')",
                new{orgA,roleA},cancellationToken:token));
            var schemaPath=$"/api/organizations/{orgA}/lab-requests/custom-fields";
            using var requiredResponse=await a.PostAsJsonAsync(schemaPath,
                new SaveLabCustomFieldBody("0000000000000000","Required import fixture","text",true,true,[]),token);
            requiredResponse.StatusCode.Should().Be(HttpStatusCode.Created);
            var required=(await requiredResponse.Content.ReadFromJsonAsync<MutationLabCustomFieldDto>(token))!;
            await Status(a.PostAsync(CommitRoute(orgA,doc),null,token),HttpStatusCode.Conflict,token,"LAB_IMPORT_CUSTOM_FIELDS_REQUIRED");
            (await CountRequests(db,orgA,token)).Should().Be(0);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestImportPreviews WHERE PreviewId=@doc AND CommittedAt IS NULL",
                new{doc},cancellationToken:token))).Should().Be(1);
            using var inactiveResponse=await a.PutAsJsonAsync(schemaPath+"/"+required.FieldId,
                new SaveLabCustomFieldBody(required.SchemaVersion,"Required import fixture","text",true,false,[]),token);
            inactiveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var inactive=(await inactiveResponse.Content.ReadFromJsonAsync<MutationLabCustomFieldDto>(token))!;

            // Force the second line insert to fail after the first request+line was inserted.
            // XACT_ABORT/rollback must leave neither requests nor a committed receipt.
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestLines AFTER INSERT AS
                BEGIN
                    IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId={orgA} AND [Text]='Block second')
                        THROW 51000,'Disposable laboratory import rollback probe',1;
                END;
                """, cancellationToken: token));
            await Status(a.PostAsync(CommitRoute(orgA, doc), null, token), HttpStatusCode.InternalServerError, token);
            (await CountRequests(db, orgA, token)).Should().Be(0);
            (await CountLines(db, orgA, token)).Should().Be(0);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=@orgA",
                new{orgA},cancellationToken:token))).Should().Be(0);
            (await db.QuerySingleAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.LabRequestImportPreviews
                WHERE PreviewId=@doc AND CommittedAt IS NULL AND CommittedCount IS NULL
                """, new { doc }, cancellationToken: token))).Should().Be(1);
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER dbo.[{trigger}];", cancellationToken: token));

            // Two concurrent commits against the same preview return the same persisted receipt.
            var importCaller=OutboxTraceProbe.ResetClientOrigin(a);
            var commits = await Task.WhenAll(Commit(a, orgA, doc, token), Commit(a, orgA, doc, token));
            var importOrigins=(await db.QueryAsync<string>(new CommandDefinition("""
                SELECT o.TraceParent FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
                WHERE a.OrganizationId=@orgA ORDER BY a.RequestId
                """,new{orgA},cancellationToken:token))).ToArray();
            importOrigins.Should().HaveCount(2).And.OnlyContain(origin=>traceProbe.IsObservedServer(origin));
            var importOrigin=importOrigins.Distinct().Should().ContainSingle().Subject;
            importOrigin.Should().StartWith(importCaller[..36]).And.NotBe(importCaller);
            OutboxTraceProbe.ResetClientOrigin(a);
            commits[0].Should().Be(commits[1]);
            commits[0].PreviewId.Should().Be(doc);
            commits[0].RequestCount.Should().Be(2);
            (await CountRequests(db, orgA, token)).Should().Be(2);
            (await CountLines(db, orgA, token)).Should().Be(2);
            var stored = (await db.QueryAsync<StoredRequest>(new CommandDefinition("""
                SELECT r.Subject,r.Notes,r.State,l.[Text] AS Line,r.CreatedByUserId,r.UpdatedByUserId
                FROM dbo.LabRequests r JOIN dbo.LabRequestLines l ON l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId
                WHERE r.OrganizationId=@orgA ORDER BY r.RequestId
                """, new { orgA }, cancellationToken: token))).ToArray();
            stored.Should().Equal(new StoredRequest("First", "Note", "draft", "First line", actorA, actorA),
                new StoredRequest("Second", null, "draft", "Block second", actorA, actorA));
            (await Preview(a, orgA, doc, token)).CommittedCount.Should().Be(2);
            (await Commit(a, orgA, doc, token)).Should().Be(commits[0]);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationSettings SET ImportEnabled=0 WHERE OrganizationId=@orgA AND BranchId IS NULL",
                new { orgA }, cancellationToken: token));
            (await Commit(a, orgA, doc, token)).Should().Be(commits[0]);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationSettings SET ImportEnabled=1 WHERE OrganizationId=@orgA AND BranchId IS NULL",
                new { orgA }, cancellationToken: token));
            // One audit event and durable outbox intent per actual imported request; replay cannot
            // duplicate either. All events carry one opaque server-created import correlation.
            var audit = (await db.QueryAsync(new CommandDefinition("""
                SELECT a.RequestId,a.ChangeType,a.CorrelationId,o.EventId,o.TraceParent
                FROM dbo.LabRequestAudit a JOIN dbo.LabRequestOutbox o ON o.EventId=a.EventId
                WHERE a.OrganizationId=@orgA ORDER BY a.RequestId
                """,new{orgA},cancellationToken:token))).ToArray();
            audit.Length.Should().Be(2);
            audit.Select(x=>(long)x.RequestId).Distinct().Should().HaveCount(2);
            audit.Select(x=>(string)x.ChangeType).Should().OnlyContain(x=>x=="created");
            audit.Select(x=>(string)x.TraceParent).Should().OnlyContain(origin=>origin==importOrigin);
            var correlation=audit.Select(x=>(string)x.CorrelationId).Distinct().Single();
            Guid.TryParseExact(correlation,"N",out _).Should().BeTrue();


            // A stored receipt does not bypass permission checks on a retry.
            await SetWritePermission(db, orgA, roleA, false, token);
            await Status(a.PostAsync(CommitRoute(orgA, doc), null, token), HttpStatusCode.Forbidden, token);
            await SetWritePermission(db, orgA, roleA, true, token);

            var bad = await Upload(a, orgA, "Subject,Notes,Line\n,Notes,Line", token);
            var badPreview = await Preview(a, orgA, bad, token);
            badPreview.CanCommit.Should().BeFalse();
            badPreview.Rows.Single().Issues.Should().Contain(issue => issue.Code=="IMPORT_TEXT_REQUIRED");
            await Status(a.PostAsync(CommitRoute(orgA, bad), null, token), HttpStatusCode.Conflict, token, "LAB_IMPORT_NOT_COMMITTABLE");

            // The SQL stage itself must reject malformed JSON with a typed status and no row,
            // even if an internal caller accidentally supplies a corrupted snapshot.
            var malformed = await Upload(a, orgA, "Subject,Notes,Line\nMalformed,,Line", token);
            var sourceSha = await db.QuerySingleAsync<byte[]>(new CommandDefinition("SELECT Sha256 FROM dbo.PrivateDocuments WHERE Id=@malformed",
                new { malformed }, cancellationToken: token));
            var invalidSql = await db.QuerySingleAsync<SqlStatus>(new CommandDefinition("dbo.sp_LabRequestImport_StorePreview", new
            {
                OrganizationId=orgA, ActorUserId=actorA, PreviewId=malformed, SourceSha256=sourceSha,
                SnapshotJson="not-json", RowCount=1, HasErrors=false,
            }, commandType:System.Data.CommandType.StoredProcedure, cancellationToken:token));
            invalidSql.Status.Should().Be(4);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestImportPreviews WHERE PreviewId=@malformed",
                new { malformed }, cancellationToken: token))).Should().Be(0);

            // A corrupted server-side snapshot is not trusted just because its HasErrors flag is false.
            // Alter the disposable DB row directly (never an API mutation) to verify defense in depth.
            var corrupted = await Upload(a, orgA, "Subject,Notes,Line\nCorrupted,,Line", token);
            await Preview(a, orgA, corrupted, token);
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.LabRequestImportPreviews SET SnapshotJson=
                    N'[{"rowNumber":2,"subject":"Corrupted","notes":{"unexpected":"object"},"line":"Line","issues":[]}]'
                WHERE PreviewId=@corrupted AND OrganizationId=@orgA
                """, new { corrupted, orgA }, cancellationToken:token));
            await Status(a.PostAsync(CommitRoute(orgA, corrupted), null, token),
                HttpStatusCode.InternalServerError, token, "LAB_IMPORT_SNAPSHOT_INVALID");
            (await CountRequests(db, orgA, token)).Should().Be(2);

            var expired = await Upload(a, orgA, "Subject,Notes,Line\nExpired,,Line", token);
            await Preview(a, orgA, expired, token);
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.PrivateDocuments SET CreatedAt=DATEADD(HOUR,-2,SYSUTCDATETIME()),
                    ExpiresAt=DATEADD(HOUR,-1,SYSUTCDATETIME()) WHERE Id=@expired
                """, new { expired }, cancellationToken: token));
            await Status(a.PostAsync(CommitRoute(orgA, expired), null, token), HttpStatusCode.NotFound, token);

            var changed = await Upload(a, orgA, "Subject,Notes,Line\nChanged,,Line", token);
            await Preview(a, orgA, changed, token);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.PrivateDocuments SET Sha256=HASHBYTES('SHA2_256','different') WHERE Id=@changed",
                new { changed }, cancellationToken: token));
            await Status(a.PostAsync(CommitRoute(orgA, changed), null, token), HttpStatusCode.NotFound, token);

            var deleted = await Upload(a, orgA, "Subject,Notes,Line\nDeleted,,Line", token);
            await Preview(a, orgA, deleted, token);
            await Status(a.DeleteAsync($"/api/documents/{orgA}/{deleted}", token), HttpStatusCode.NoContent, token);
            await Status(a.PostAsync(CommitRoute(orgA, deleted), null, token), HttpStatusCode.NotFound, token);

            // Explicitly verify the existing document metadata cleanup cascades staging, not business data.
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.PrivateDocuments WHERE Id=@deleted AND OrganizationId=@orgA",
                new { deleted, orgA }, cancellationToken: token));
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestImportPreviews WHERE PreviewId=@deleted",
                new { deleted }, cancellationToken: token))).Should().Be(0);
            (await CountRequests(db, orgA, token)).Should().Be(2);
            (await CountRequests(db, orgB, token)).Should().Be(0);

            // Once imported requests have valid custom values, required
            // tightening is allowed. A previously authorized committed receipt
            // is still replayable; the guard only applies to new writes.
            using var optionalResponse=await a.PutAsJsonAsync(schemaPath+"/"+inactive.FieldId,
                new SaveLabCustomFieldBody(inactive.SchemaVersion,"Required import fixture","text",false,true,[]),token);
            optionalResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var optional=(await optionalResponse.Content.ReadFromJsonAsync<MutationLabCustomFieldDto>(token))!;
            var importedIds=await db.QueryAsync<long>(new CommandDefinition("SELECT RequestId FROM dbo.LabRequests WHERE OrganizationId=@orgA ORDER BY RequestId",
                new{orgA},cancellationToken:token));
            foreach(var requestId in importedIds)
            {
                var requestPath=$"/api/organizations/{orgA}/lab-requests/{requestId}";
                var detail=await a.GetFromJsonAsync<LabRequestDto>(requestPath,token);
                Assert.NotNull(detail);
                var body=new SaveLabRequestBody(detail.Subject,detail.Notes,detail.Lines.Select(x=>(string?)x.Text).ToList(),
                    detail.Version,new SaveLabCustomFieldValues(optional.SchemaVersion,
                        [new(optional.FieldId,JsonSerializer.SerializeToElement("Filled"))]));
                using var saved=await a.PutAsJsonAsync(requestPath,body,token);
                saved.StatusCode.Should().Be(HttpStatusCode.OK);
            }
            using var tightened=await a.PutAsJsonAsync(schemaPath+"/"+optional.FieldId,
                new SaveLabCustomFieldBody(optional.SchemaVersion,"Required import fixture","text",true,true,[]),token);
            tightened.StatusCode.Should().Be(HttpStatusCode.OK);
            (await Commit(a,orgA,doc,token)).Should().Be(commits[0]);
            (await CountRequests(db,orgA,token)).Should().Be(2);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]", cancellationToken: token));
            foreach (var org in new[] { orgA, orgB }.Where(id => id > 0))
            {
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCustomValues WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCustomOptions WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCustomFields WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCustomSchemas WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@org;
                    DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.PrivateDocuments WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationSettingsAudit WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationSettings WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """, new { org }, cancellationToken: token));
            }
            if (Directory.Exists(storage)) Directory.Delete(storage, true);
        }
    }

    private sealed record StoredRequest(string Subject, string? Notes, string State, string Line, int CreatedByUserId, int UpdatedByUserId);
    private sealed record UploadedDocument(Guid Id);
    private sealed record SqlStatus(int Status, string? Payload);

    private static string PreviewRoute(long org, Guid document) => $"/api/organizations/{org}/lab-requests/imports/{document}/preview";
    private static string CommitRoute(long org, Guid preview) => $"/api/organizations/{org}/lab-requests/imports/{preview}/commit";

    private static async Task<int> Register(HttpClient client, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"import-lab-{Guid.NewGuid():N}@example.invalid", Guid.NewGuid().ToString("N")+"Aa1!", "Import", "Fixture"), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<(long Organization, long Role)> SeedOrganization(SqlConnection db, int user, CancellationToken token)
    {
        var org = await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name = $"Import fixture {Guid.NewGuid():N}" }, cancellationToken: token));
        var role = await db.QuerySingleAsync<long>(new CommandDefinition(
            "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'Import fixture role')",
            new { org }, cancellationToken: token));
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
            INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            VALUES(@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read'),
                (@org,@role,'documents.read'),(@org,@role,'documents.write'),(@org,@role,'documents.delete');
            """, new { org, user, role }, cancellationToken: token));
        return (org, role);
    }

    private static Task SetWritePermission(SqlConnection db, long org, long role, bool enabled, CancellationToken token) =>
        db.ExecuteAsync(new CommandDefinition(enabled
            ? "INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES(@org,@role,'requests.write')"
            : "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='requests.write'",
            new { org, role }, cancellationToken: token));

    private static Task<int> CountRequests(SqlConnection db, long org, CancellationToken token) =>
        db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=@org", new { org }, cancellationToken: token));

    private static Task<int> CountLines(SqlConnection db, long org, CancellationToken token) =>
        db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestLines WHERE OrganizationId=@org", new { org }, cancellationToken: token));

    private static async Task<Guid> Upload(HttpClient client, long org, string csv, CancellationToken token)
    {
        using var content = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        using var response = await client.PostAsync($"/api/documents/{org}?fileName=fixture.csv", content, token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(token));
        return (await response.Content.ReadFromJsonAsync<UploadedDocument>(token))!.Id;
    }

    private static async Task<LabRequestImportPreview> Preview(HttpClient client, long org, Guid doc, CancellationToken token)
    {
        using var response = await client.PostAsync(PreviewRoute(org, doc), null, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(token));
        return (await response.Content.ReadFromJsonAsync<LabRequestImportPreview>(token))!;
    }

    private static async Task<LabRequestImportReceipt> Commit(HttpClient client, long org, Guid preview, CancellationToken token)
    {
        using var response = await client.PostAsync(CommitRoute(org, preview), null, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(token));
        return (await response.Content.ReadFromJsonAsync<LabRequestImportReceipt>(token))!;
    }

    private static async Task Status(Task<HttpResponseMessage> task, HttpStatusCode expected, CancellationToken token, string? code = null)
    {
        using var response = await task;
        var body = await response.Content.ReadAsStringAsync(token);
        response.StatusCode.Should().Be(expected, body);
        if (code is not null) body.Should().Contain(code);
    }
}
