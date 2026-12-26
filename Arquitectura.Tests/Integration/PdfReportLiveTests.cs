using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BuildingBlocks.Abstractions.Documents;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modules.Auth.Contracts;
using Modules.Documents.Contracts;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

// Create/PUT now records durable audit/outbox events; share the global worker isolation.
[Collection("LabRequestOutboxIsolation")]
public sealed class PdfReportLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL, Redis and Hangfire.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task RealHangfirePdfIsMultipagePrivateAndFencedBySourceVersionAndCancellation()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = Path.Combine(Path.GetTempPath(), "arquitectura-reports-live-" + Guid.NewGuid().ToString("N"));
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var db = new SqlConnection(connectionString);
        await db.OpenAsync(token);
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production"); // disposable CI with explicit opt-in, not a production deployment
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("Documents:Reports:Enabled", "true");
            builder.UseSetting("Documents:Reports:License", "Community");
            builder.UseSetting("LabRequests:Outbox:Enabled", "false"); // isolate global request-event delivery in this fixture
            builder.UseSetting("Documents:Storage:RootDirectory", storage);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        var userA = await Register(a, token);
        var userB = await Register(b, token);
        long org = 0;
        try
        {
            org = await db.QuerySingleAsync<long>(new CommandDefinition(
                "INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
                new {name="PDF fixture-"+Guid.NewGuid().ToString("N")},cancellationToken:token));
            var role = await db.QuerySingleAsync<long>(new CommandDefinition(
                "INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT INSERTED.RoleId VALUES(@org,'PDF fixture')",
                new {org},cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'documents.read'),(@org,@role,'documents.write'),
                  (@org,@role,'requests.read'),(@org,@role,'requests.write'),(@org,@role,'requests.notes.read');
                INSERT dbo.OrganizationMemberships VALUES(@org,@userA,1),(@org,@userB,1);
                INSERT dbo.OrganizationMembershipRoles VALUES(@org,@userA,@role),(@org,@userB,@role);
                """, new {org,role,userA,userB},cancellationToken:token));
            var lines = Enumerable.Range(1,50).Select(i=>(string?)$"Line {i:D2}: {new string('R',160)}").ToList();
            var sourceRoute=$"/api/organizations/{org}/lab-requests";
            using var sourceResponse=await a.PostAsJsonAsync(sourceRoute,new SaveLabRequestBody("Neutral laboratory fixture","NOTES_MUST_NOT_BE_PRINTED",lines),token);
            Assert.Equal(HttpStatusCode.Created,sourceResponse.StatusCode);
            var source=await sourceResponse.Content.ReadFromJsonAsync<LabRequestDto>(token);
            Assert.NotNull(source);
            var requestId=long.Parse(source.RequestId,CultureInfo.InvariantCulture);
            Assert.Equal("NOTES_MUST_NOT_BE_PRINTED",source.Notes);
            // Notes permission is required only by the fixture Save; PDF is a broad row-read
            // projection that must still work when independent Notes permission is revoked.
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='requests.notes.read'",new{org,role},cancellationToken:token));
            using(var masked=await a.GetAsync($"{sourceRoute}/{requestId}",token))
            {
                Assert.Equal(HttpStatusCode.OK,masked.StatusCode);
                var maskedSource=await masked.Content.ReadFromJsonAsync<LabRequestDto>(token);Assert.NotNull(maskedSource);
                Assert.Null(maskedSource.Notes);Assert.Equal(source.Version,maskedSource.Version);
            }
            var reportRoute=$"/api/documents/{org}/reports";
            using var accepted=await a.PostAsJsonAsync($"{reportRoute}/{requestId}",new CreatePdfReportBody("en-US"),token);
            Assert.Equal(HttpStatusCode.Accepted,accepted.StatusCode);
            var queued=await accepted.Content.ReadFromJsonAsync<PdfReportJobDto>(token);
            Assert.NotNull(queued);
            Assert.Equal(source.Version,queued.SourceVersion);
            var jobRoute=$"{reportRoute}/{queued.Id}";
            Assert.Equal(jobRoute,accepted.Headers.Location?.OriginalString);
            PdfReportJobDto? completed=null;
            for(var i=0;i<90;i++)
            {
                using var response=await a.GetAsync(jobRoute,token);
                Assert.Equal(HttpStatusCode.OK,response.StatusCode);
                completed=await response.Content.ReadFromJsonAsync<PdfReportJobDto>(token);
                Assert.NotNull(completed);
                if(completed.State is "Completed" or "Failed" or "Cancelled") break;
                await Task.Delay(TimeSpan.FromSeconds(1),token);
            }
            Assert.NotNull(completed);
            Assert.True(completed.State=="Completed",$"Report state {completed.State}, code {completed.ErrorCode}");
            Assert.NotNull(completed.DocumentId);
            var documentId=completed.DocumentId.Value;
            var downloadRoute=$"/api/documents/{org}/{documentId}/content";
            using var downloaded=await a.GetAsync(downloadRoute,token);
            Assert.Equal(HttpStatusCode.OK,downloaded.StatusCode);
            Assert.Equal("application/pdf",downloaded.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment",downloaded.Content.Headers.ContentDisposition?.DispositionType);
            Assert.True(downloaded.Headers.CacheControl?.NoStore);
            var bytes=await downloaded.Content.ReadAsByteArrayAsync(token);
            Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
            var pdf=Encoding.Latin1.GetString(bytes);
            Assert.Contains("Request report",pdf);
            Assert.True(Regex.Matches(pdf,@"/Type\s*/Page\b").Count>1);
            var hash=await db.QuerySingleAsync<byte[]>(new CommandDefinition("SELECT Sha256 FROM dbo.PrivateDocuments WHERE Id=@documentId AND State=1 AND SourceVersion=@version",new{documentId,version=Convert.FromHexString(source.Version)},cancellationToken:token));
            Assert.Equal(hash,SHA256.HashData(bytes));
            using(var status=await b.GetAsync(jobRoute,token)) Assert.Equal(HttpStatusCode.NotFound,status.StatusCode);
            using(var download=await b.GetAsync(downloadRoute,token)) Assert.Equal(HttpStatusCode.NotFound,download.StatusCode);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode='requests.read'",new{org,role},cancellationToken:token));
            using(var status=await a.GetAsync(jobRoute,token)) Assert.Equal(HttpStatusCode.Forbidden,status.StatusCode);
            using(var download=await a.GetAsync(downloadRoute,token)) Assert.Equal(HttpStatusCode.NotFound,download.StatusCode);
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,'requests.read'),(@org,@role,'requests.notes.read')",new{org,role},cancellationToken:token));

            // Stop only this disposable dispatch loop, then exercise the actual SQL fencing paths
            // deterministically without racing the worker. A staged blob is never Ready on failure.
            await factory.Services.GetServices<IHostedService>().OfType<PdfReportDispatchService>().Single().StopAsync(token);
            await using var scope=factory.Services.CreateAsyncScope();
            var repository=scope.ServiceProvider.GetRequiredService<IPdfReportJobRepository>();
            var store=scope.ServiceProvider.GetRequiredService<IPrivateDocumentFileStore>();
            var staleJob=Guid.NewGuid();var staleExecution=Guid.NewGuid();var staleDoc=Guid.NewGuid();
            Assert.True((await repository.CreateAsync(org,userA,requestId,staleJob,"es-ES",token)).IsSuccess);
            var claim=await repository.ClaimAsync(staleJob,staleExecution,staleDoc,token);
            Assert.True(claim.TryGetValue(out var claims)); Assert.NotNull(claims); Assert.Single(claims);
            var duplicate=await repository.ClaimAsync(staleJob,Guid.NewGuid(),Guid.NewGuid(),token);
            Assert.True(duplicate.TryGetValue(out var dup)); Assert.NotNull(dup); Assert.Empty(dup);
            using(var updated=await a.PutAsJsonAsync($"{sourceRoute}/{requestId}",new SaveLabRequestBody("Changed subject",null,lines,source.Version),token))
                Assert.Equal(HttpStatusCode.OK,updated.StatusCode);
            using var staged=new MemoryStream(bytes);
            var publish=await store.PublishAsync(staleDoc,"application/pdf",staged,token);
            Assert.True(publish.TryGetValue(out var file)); Assert.NotNull(file);
            Assert.True((await repository.CompleteAsync(staleJob,staleExecution,staleDoc,file,token)).IsFailure);
            var stale=await repository.FindAsync(org,userA,staleJob,token);
            Assert.True(stale.TryGetValue(out var staleState)); Assert.NotNull(staleState);Assert.Equal("Failed",staleState.State);Assert.Null(staleState.DocumentId);
            using(var inaccessible=await a.GetAsync($"/api/documents/{org}/{staleDoc}/content",token)) Assert.Equal(HttpStatusCode.NotFound,inaccessible.StatusCode);
            var cancelledJob=Guid.NewGuid();var cancelledExecution=Guid.NewGuid();var cancelledDoc=Guid.NewGuid();
            Assert.True((await repository.CreateAsync(org,userA,requestId,cancelledJob,"es-ES",token)).IsSuccess);
            var cancelledClaim=await repository.ClaimAsync(cancelledJob,cancelledExecution,cancelledDoc,token);
            Assert.True(cancelledClaim.TryGetValue(out var cancelledClaims)); Assert.NotNull(cancelledClaims);Assert.Single(cancelledClaims);
            using(var cancellation=await a.DeleteAsync($"{reportRoute}/{cancelledJob}",token)) Assert.Equal(HttpStatusCode.NoContent,cancellation.StatusCode);
            using var second=new MemoryStream(bytes);
            var secondPublish=await store.PublishAsync(cancelledDoc,"application/pdf",second,token);
            Assert.True(secondPublish.TryGetValue(out var secondFile)); Assert.NotNull(secondFile);
            Assert.True((await repository.CompleteAsync(cancelledJob,cancelledExecution,cancelledDoc,secondFile,token)).IsFailure);
            var cancelled=await repository.FindAsync(org,userA,cancelledJob,token);
            Assert.True(cancelled.TryGetValue(out var cancelledState)); Assert.NotNull(cancelledState);Assert.Equal("Cancelled",cancelledState.State);Assert.Null(cancelledState.DocumentId);
            using(var inaccessible=await a.GetAsync($"/api/documents/{org}/{cancelledDoc}/content",token)) Assert.Equal(HttpStatusCode.NotFound,inaccessible.StatusCode);
            // A worker that begins before expiry but waits across the organization lock until
            // after its lease expires must never publish. Confirm a SQL blocking session before
            // the deadline and use the SQL Server clock, not a local sleep estimate.
            var expiredJob=Guid.NewGuid();var expiredExecution=Guid.NewGuid();var expiredDoc=Guid.NewGuid();
            Assert.True((await repository.CreateAsync(org,userA,requestId,expiredJob,"es-ES",token)).IsSuccess);
            var expiredClaim=await repository.ClaimAsync(expiredJob,expiredExecution,expiredDoc,token);
            Assert.True(expiredClaim.TryGetValue(out var expiredClaims));Assert.NotNull(expiredClaims);Assert.Single(expiredClaims);
            using var expiringStream=new MemoryStream(bytes);
            var expiringPublish=await store.PublishAsync(expiredDoc,"application/pdf",expiringStream,token);
            Assert.True(expiringPublish.TryGetValue(out var expiringFile));Assert.NotNull(expiringFile);
            var leaseUntil=await db.QuerySingleAsync<DateTimeOffset>(new CommandDefinition(
                "UPDATE dbo.PdfReportJobs SET LeaseUntil=DATEADD(SECOND,5,SYSUTCDATETIME()) OUTPUT inserted.LeaseUntil WHERE Id=@expiredJob",
                new{expiredJob},cancellationToken:token));
            var blockingSession=await db.QuerySingleAsync<int>(new CommandDefinition("SELECT @@SPID",cancellationToken:token));
            await using(var lockTransaction=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition("SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@org",new{org},transaction:lockTransaction,cancellationToken:token));
                var blocked=repository.CompleteAsync(expiredJob,expiredExecution,expiredDoc,expiringFile,token);
                bool completionFailed;
                try
                {
                    var blockedBeforeExpiry=false;
                    for(var poll=0;poll<40;poll++)
                    {
                        var waiting=await db.QuerySingleAsync<bool>(new CommandDefinition("""
                            SELECT CAST(CASE WHEN SYSUTCDATETIME()<@leaseUntil AND EXISTS(
                                SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id=@blockingSession
                            ) THEN 1 ELSE 0 END AS BIT);
                            """,new{leaseUntil,blockingSession},transaction:lockTransaction,cancellationToken:token));
                        if(waiting){blockedBeforeExpiry=true;break;}
                        if(blocked.IsCompleted)break;
                        await Task.Delay(TimeSpan.FromMilliseconds(100),token);
                    }
                    Assert.True(blockedBeforeExpiry,"Completion must already be waiting before lease expiry.");
                    for(var poll=0;poll<100;poll++)
                    {
                        if(await db.QuerySingleAsync<bool>(new CommandDefinition("SELECT CAST(CASE WHEN SYSUTCDATETIME()>=@leaseUntil THEN 1 ELSE 0 END AS BIT)",
                            new{leaseUntil},transaction:lockTransaction,cancellationToken:token)))break;
                        await Task.Delay(TimeSpan.FromMilliseconds(100),token);
                    }
                    Assert.True(await db.QuerySingleAsync<bool>(new CommandDefinition("SELECT CAST(CASE WHEN SYSUTCDATETIME()>=@leaseUntil THEN 1 ELSE 0 END AS BIT)",
                        new{leaseUntil},transaction:lockTransaction,cancellationToken:token)));
                    Assert.False(blocked.IsCompleted);
                }
                finally
                {
                    await lockTransaction.CommitAsync(CancellationToken.None);
                    completionFailed=(await blocked).IsFailure;
                }
                Assert.True(completionFailed);
            }
            Assert.Equal(0,await db.QuerySingleAsync<int>(new CommandDefinition("SELECT CAST(State AS INT) FROM dbo.PrivateDocuments WHERE Id=@expiredDoc",new{expiredDoc},cancellationToken:token)));
            using(var inaccessible=await a.GetAsync($"/api/documents/{org}/{expiredDoc}/content",token)) Assert.Equal(HttpStatusCode.NotFound,inaccessible.StatusCode);
            using(var cancellation=await a.DeleteAsync($"{reportRoute}/{expiredJob}",token)) Assert.Equal(HttpStatusCode.NoContent,cancellation.StatusCode);
            var reservations=await Task.WhenAll(Enumerable.Range(0,7).Select(_=>repository.CreateAsync(org,userA,requestId,Guid.NewGuid(),"es-ES",token)));
            Assert.Equal(5,reservations.Count(x=>x.IsSuccess));Assert.Equal(2,reservations.Count(x=>x.IsFailure));
        }
        finally
        {
            if(org>0) await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.PdfReportJobs WHERE OrganizationId=@org;
                DELETE dbo.PrivateDocuments WHERE OrganizationId=@org;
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
                """,new{org},cancellationToken:CancellationToken.None));
            if(Directory.Exists(storage))Directory.Delete(storage,true);
        }
    }

    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",new RegisterRequest($"report-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Report","Fixture"),token);
        Assert.Equal(HttpStatusCode.Created,response.StatusCode);
        var auth=await response.Content.ReadFromJsonAsync<AuthResponse>(token);Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }
}
