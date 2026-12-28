using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Modules.Auth.Contracts;
using Modules.Documents.Contracts;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Infrastructure.Persistence;
using Modules.Documents.Persistence;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Actual authenticated HTTP, SQL authorization, and private disk lifecycle on disposable CI infrastructure.</summary>
public sealed class DocumentStorageLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task PrivateDocumentLifecycleEnforcesFreshScopeActorPermissionsIntegrityAndRecovery()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = Path.Combine(Path.GetTempPath(), "arquitectura-docs-live-" + Guid.NewGuid().ToString("N"));
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("Documents:Storage:RootDirectory", storage);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var clientA = factory.CreateClient();
        using var clientB = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        var userA = await Register(clientA, token);
        var userB = await Register(clientB, token);
        var organizations = new List<long>();
        try
        {
            var orgA = await AddOrganization(connection, token);
            organizations.Add(orgA);
            var orgB = await AddOrganization(connection, token);
            organizations.Add(orgB);
            var roleA = await AddRole(connection, orgA, [userA, userB], token);
            await AddRole(connection, orgB, [userA], token);

            using (var unauthenticated = await anonymous.GetAsync($"/api/documents/{orgA}/{Guid.NewGuid()}", token))
                Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
            using (var bad = await Upload(clientA, orgA, "../escape.csv", DocumentFilePolicy.Csv, "a,b\n1,2", token))
                Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            using (var spoof = await Upload(clientA, orgA, "fake.pdf", DocumentFilePolicy.Pdf, "not a PDF", token))
                Assert.Equal(HttpStatusCode.BadRequest, spoof.StatusCode);

            using var upload = await Upload(clientA, orgA, "medición.csv", DocumentFilePolicy.Csv, "a,b\n1,2", token);
            Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
            var doc = await upload.Content.ReadFromJsonAsync<DocumentDto>(token);
            Assert.NotNull(doc);
            var path = $"/api/documents/{orgA}/{doc.Id}";
            var filePath = Path.Combine(storage, doc.Id.ToString("N") + ".blob");
            Assert.True(File.Exists(filePath));
            Assert.Equal(7, doc.SizeBytes);

            await using var scope = factory.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
            var files = scope.ServiceProvider.GetRequiredService<IPrivateDocumentFileStore>();
            var foreignStore = new PrivateDocumentFileStore(Options.Create(new PrivateDocumentStorageOptions { RootDirectory = storage + "-other" }));
            var foreignRepository = new DocumentRepository(scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>(),
                foreignStore, NullLogger<DocumentRepository>.Instance);
            Assert.True((await foreignRepository.FindAsync(orgA, userA, doc.Id, token)).IsFailure);

            using (var status = await clientA.GetAsync(path, token))
                Assert.Equal(HttpStatusCode.OK, status.StatusCode);
            using (var downloaded = await clientA.GetAsync(path + "/content", token))
            {
                Assert.Equal(HttpStatusCode.OK, downloaded.StatusCode);
                Assert.Equal("a,b\n1,2", await downloaded.Content.ReadAsStringAsync(token));
                Assert.Equal("attachment", downloaded.Content.Headers.ContentDisposition?.DispositionType);
                Assert.True(downloaded.Headers.CacheControl?.NoStore);
            }
            using (var wrongOwner = await clientB.GetAsync(path + "/content?userId=" + userA, token))
                Assert.Equal(HttpStatusCode.NotFound, wrongOwner.StatusCode);
            using (var wrongOwnerDelete = await clientB.DeleteAsync(path, token))
                Assert.Equal(HttpStatusCode.NotFound, wrongOwnerDelete.StatusCode);
            using (var wrongOrg = await clientA.GetAsync($"/api/documents/{orgB}/{doc.Id}/content", token))
                Assert.Equal(HttpStatusCode.NotFound, wrongOrg.StatusCode);

            // The same organization's second reader may see the request, never the owner's attachment.
            await Sql(connection,"INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read')",
                token,("@org",orgA),("@role",roleA));
            await using var requestCommand=connection.CreateCommand();
            requestCommand.CommandText="""
              INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
              OUTPUT INSERTED.RequestId,CONVERT(VARCHAR(16),CONVERT(BINARY(8),INSERTED.Version),2)
              VALUES(@org,'Trace fixture','draft',@user,@user,SYSUTCDATETIME(),SYSUTCDATETIME());
              """;
            requestCommand.Parameters.AddWithValue("@org",orgA);
            requestCommand.Parameters.AddWithValue("@user",userA);
            long requestId;string requestVersion;
            await using(var reader=await requestCommand.ExecuteReaderAsync(token))
            {
                Assert.True(await reader.ReadAsync(token));
                requestId=reader.GetInt64(0);requestVersion=reader.GetString(1);
            }
            var traceRoute=$"/api/organizations/{orgA}/lab-requests/{requestId}";
            var attachRoute=traceRoute+$"/attachments/{doc.Id}";
            using(var deniedAttach=await clientB.PostAsJsonAsync(attachRoute,new AttachLabRequestBody(requestVersion),token))
                Assert.Equal(HttpStatusCode.NotFound,deniedAttach.StatusCode);
            for(var attempt=0;attempt<2;attempt++)
            {
                using var attached=await clientA.PostAsJsonAsync(attachRoute,new AttachLabRequestBody(requestVersion),token);
                Assert.Equal(HttpStatusCode.OK,attached.StatusCode);
                var trace=await attached.Content.ReadFromJsonAsync<LabRequestTraceDto>(token);
                Assert.NotNull(trace);Assert.Equal(doc.Id,Assert.Single(trace.Attachments).Id);
                Assert.Equal(requestVersion,trace.Attachments[0].SourceVersion);
            }
            var otherTrace=await clientB.GetFromJsonAsync<LabRequestTraceDto>(traceRoute+"/trace",token);
            Assert.NotNull(otherTrace);Assert.Empty(otherTrace.Attachments);
            using(var ownerOnly=await clientB.GetAsync(path+"/content",token))
                Assert.Equal(HttpStatusCode.NotFound,ownerOnly.StatusCode);
            using(var ownerDownload=await clientA.GetAsync(path+"/content",token))
            {
                Assert.Equal(HttpStatusCode.OK,ownerDownload.StatusCode);
                Assert.Equal("a,b\n1,2",await ownerDownload.Content.ReadAsStringAsync(token));
            }
            await Sql(connection,"DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='requests.read'",
                token,("@org",orgA),("@role",roleA));
            using(var deniedSource=await clientA.GetAsync(path+"/content",token))
                Assert.Equal(HttpStatusCode.NotFound,deniedSource.StatusCode);
            await Sql(connection,"INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'requests.read')",
                token,("@org",orgA),("@role",roleA));

            await Sql(connection, "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='documents.read'",
                token, ("@org", orgA), ("@role", roleA));
            using (var denied = await clientA.GetAsync(path + "/content", token))
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            await Sql(connection, "INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'documents.read')",
                token, ("@org", orgA), ("@role", roleA));

            await Sql(connection, "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='documents.delete'",
                token, ("@org", orgA), ("@role", roleA));
            using (var denied = await clientA.DeleteAsync(path, token))
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            await Sql(connection, "INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'documents.delete')",
                token, ("@org", orgA), ("@role", roleA));

            await Sql(connection, "UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=@org AND UserId=@user",
                token, ("@org", orgA), ("@user", userA));
            using (var revoked = await clientA.GetAsync(path, token))
                Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
            await Sql(connection, "UPDATE dbo.OrganizationMemberships SET IsActive=1 WHERE OrganizationId=@org AND UserId=@user",
                token, ("@org", orgA), ("@user", userA));

            // Same-size tampering is detected before any byte is returned.
            await File.WriteAllTextAsync(filePath, "x,y\n3,4", token);
            using (var tampered = await clientA.GetAsync(path + "/content", token))
                Assert.Equal(HttpStatusCode.NotFound, tampered.StatusCode);
            using (var deletion = await clientA.DeleteAsync(path, token))
                Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
            using (var unavailable = await clientA.GetAsync(path, token))
                Assert.Equal(HttpStatusCode.NotFound, unavailable.StatusCode);

            Assert.True((await foreignRepository.ClaimCleanupAsync(token)).TryGetValue(out var foreignClaim));
            Assert.NotNull(foreignClaim);
            Assert.DoesNotContain(doc.Id, foreignClaim);
            using var recovery = new DocumentRecoveryService(factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<DocumentRecoveryService>.Instance, factory.Services.GetRequiredService<TimeProvider>());
            Assert.True((await recovery.RecoverAsync(token)).IsSuccess);
            Assert.False(File.Exists(filePath));

            // Even a ready, intact file is undisclosable after its server-side expiry.
            using (var expiringUpload = await Upload(clientA, orgA, "expired.csv", DocumentFilePolicy.Csv, "x,y", token))
            {
                Assert.Equal(HttpStatusCode.Created, expiringUpload.StatusCode);
                var expired = await expiringUpload.Content.ReadFromJsonAsync<DocumentDto>(token);
                Assert.NotNull(expired);
                var expiredPath = Path.Combine(storage, expired.Id.ToString("N") + ".blob");
                Assert.True(File.Exists(expiredPath));
                await Sql(connection, "UPDATE dbo.PrivateDocuments SET CreatedAt=DATEADD(HOUR,-25,SYSUTCDATETIME()),ExpiresAt=DATEADD(HOUR,-1,SYSUTCDATETIME()) WHERE Id=@id",
                    token, ("@id", expired.Id));
                using (var expiredStatus = await clientA.GetAsync($"/api/documents/{orgA}/{expired.Id}", token))
                    Assert.Equal(HttpStatusCode.NotFound, expiredStatus.StatusCode);
                using (var expiredContent = await clientA.GetAsync($"/api/documents/{orgA}/{expired.Id}/content", token))
                    Assert.Equal(HttpStatusCode.NotFound, expiredContent.StatusCode);
                Assert.True((await recovery.RecoverAsync(token)).IsSuccess);
                Assert.False(File.Exists(expiredPath));
            }

            // Publication happens after a reservation. Revocation between the early authorization
            // and final SQL completion cannot make a file ready.
            var pending = Guid.NewGuid();
            Assert.True((await repository.ReserveAsync(orgA, userA, pending, "pending.csv", DocumentFilePolicy.Csv, token))
                .TryGetValue(out var reservation));
            Assert.Equal(DocumentReservation.Reserved, reservation);
            using var input = new MemoryStream("pending"u8.ToArray());
            Assert.True((await files.PublishAsync(pending, DocumentFilePolicy.Csv, input, token)).TryGetValue(out var staged));
            Assert.NotNull(staged);
            await Sql(connection, "DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='documents.write'",
                token, ("@org", orgA), ("@role", roleA));
            Assert.True((await repository.CompleteAsync(orgA, userA, pending, staged, token)).IsFailure);
            Assert.True((await repository.FindAsync(orgA, userA, pending, token)).IsFailure);
            await Sql(connection, "UPDATE dbo.PrivateDocuments SET CreatedAt=DATEADD(MINUTE,-11,SYSUTCDATETIME()),ExpiresAt=DATEADD(MINUTE,-1,SYSUTCDATETIME()) WHERE Id=@id",
                token, ("@id", pending));
            Assert.True((await recovery.RecoverAsync(token)).IsSuccess);
            Assert.False(File.Exists(Path.Combine(storage, pending.ToString("N") + ".blob")));
            Assert.True((await repository.ExistsAsync(pending, token)).TryGetValue(out var exists));
            Assert.False(exists);

            // Aged orphan with no persisted metadata is reclaimed, unlike an active reservation.
            var orphan = Guid.NewGuid();
            using var orphanInput = new MemoryStream("orphan"u8.ToArray());
            Assert.True((await files.PublishAsync(orphan, DocumentFilePolicy.Csv, orphanInput, token)).IsSuccess);
            var orphanPath = Path.Combine(storage, orphan.ToString("N") + ".blob");
            File.SetLastWriteTimeUtc(orphanPath, DateTime.UtcNow.AddHours(-2));
            Assert.True((await recovery.RecoverAsync(token)).IsSuccess);
            Assert.False(File.Exists(orphanPath));

            // Concurrent reservations cannot bypass the per-owner quota.
            var results = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ =>
                repository.ReserveAsync(orgB, userA, Guid.NewGuid(), "quota.csv", DocumentFilePolicy.Csv, token)));
            var values = results.Select(result =>
            {
                Assert.True(result.TryGetValue(out var value));
                return value;
            }).ToArray();
            Assert.Equal(20, values.Count(value => value == DocumentReservation.Reserved));
            Assert.Equal(5, values.Count(value => value == DocumentReservation.QuotaExceeded));
        }
        finally
        {
            foreach (var org in organizations)
                await Sql(connection, """
                    DELETE dbo.PrivateDocuments WHERE OrganizationId=@org;
                    DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """, CancellationToken.None, ("@org", org));
            if (Directory.Exists(storage))
                Directory.Delete(storage, recursive: true);
        }
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, long org, string name, string mime, string data, CancellationToken token)
    {
        using var content = new StringContent(data);
        content.Headers.ContentType = new MediaTypeHeaderValue(mime);
        return await client.PostAsync($"/api/documents/{org}?fileName={Uri.EscapeDataString(name)}", content, token);
    }

    private static async Task<int> Register(HttpClient client, CancellationToken token)
    {
        var email = $"docs-lab-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString("N") + "Aa1!";
        using var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, password, "Document", "Fixture"), token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static async Task<long> AddOrganization(SqlConnection connection, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)";
        command.Parameters.Add("@name", SqlDbType.NVarChar, 200).Value = $"Document fixture-{Guid.NewGuid():N}";
        return (long)(await command.ExecuteScalarAsync(token))!;
    }

    private static async Task<long> AddRole(SqlConnection connection, long org, int[] users, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'Document fixture')";
        command.Parameters.AddWithValue("@org", org);
        var role = (long)(await command.ExecuteScalarAsync(token))!;
        await Sql(connection, """
            INSERT dbo.OrganizationRolePermissions VALUES
                (@org,@role,'documents.read'),(@org,@role,'documents.write'),(@org,@role,'documents.delete');
            """, token, ("@org", org), ("@role", role));
        foreach (var user in users)
            await Sql(connection, """
                INSERT dbo.OrganizationMemberships VALUES(@org,@user,1);
                INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role);
                """, token, ("@org", org), ("@user", user), ("@role", role));
        return role;
    }

    private static async Task Sql(SqlConnection connection, string sql, CancellationToken token, params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(token);
    }
}
