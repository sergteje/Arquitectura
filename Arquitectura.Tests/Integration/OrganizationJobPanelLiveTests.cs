using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Jobs;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Modules.Auth.Contracts;
using Modules.Organizations.Contracts;
using Modules.Organizations.Persistence;
using Xunit;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class OrganizationJobPanelLiveTests
{
    public static bool Enabled=>Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION")=="1";

    [Fact(Skip="Requires disposable SQL and Redis.",SkipUnless=nameof(Enabled))]
    [Trait("Category","AuthLive")]
    public async Task RealSqlAndHttpFilterBeforePagingAndAtomicallyAuthorizeCancellation()
    {
        var token=TestContext.Current.CancellationToken;
        var storage=Path.Combine(Path.GetTempPath(),"organization-jobs-fixture-"+Guid.NewGuid().ToString("N"));
        var connectionString=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var db=new SqlConnection(connectionString);await db.OpenAsync(token);
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");builder.UseSetting("Jobs:OrganizationPanel:Enabled","true");
            builder.UseSetting("Documents:Enabled","true");builder.UseSetting("Documents:Reports:Enabled","true");builder.UseSetting("Documents:Reports:License","Community");
            builder.UseSetting("Documents:Storage:RootDirectory",storage);builder.UseSetting("LabRequests:Outbox:Enabled","false");
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
        });
        using var a=factory.CreateClient();using var b=factory.CreateClient();using var anonymous=factory.CreateClient();
        var userA=await Register(a,token);var userB=await Register(b,token);
        await using var serviceScope=factory.Services.CreateAsyncScope();
        var storageResult=serviceScope.ServiceProvider.GetRequiredService<IPdfReportJobScope>().ScopeId;
        Assert.True(storageResult.TryGetValue(out var storageScope));
        long orgA=0,orgB=0;
        var global=Guid.NewGuid();var readyDoc=Guid.NewGuid();var pending=Guid.NewGuid();var completed=Guid.NewGuid();var failed=Guid.NewGuid();
        var otherOwner=Guid.NewGuid();var otherOrg=Guid.NewGuid();var otherStorage=Guid.NewGuid();var expired=Guid.NewGuid();
        var ownExport=Guid.NewGuid();var notesExport=Guid.NewGuid();var failedExport=Guid.NewGuid();var expiredExport=Guid.NewGuid();var otherExport=Guid.NewGuid();var otherOrgExport=Guid.NewGuid();
        try
        {
            orgA=await Organization(db,token);orgB=await Organization(db,token);
            var roleA=await Role(db,orgA,userA,["jobs.read","jobs.manage","requests.read","requests.read.own","requests.notes.read","documents.read","documents.write"],token);
            await Role(db,orgA,userB,["jobs.read","requests.read","documents.read"],token);
            await Role(db,orgB,userA,["jobs.read","requests.read","documents.read"],token);
            var requestA=await Request(db,orgA,userA,token);var requestB=await Request(db,orgB,userA,token);
            // Durable metadata fixtures only. Feature generation and real downloads are exercised
            // by PDF/AuthLive, scoped-grid/AuthLive and the browser end-to-end job panel test.
            // No fake blobs or feature action endpoints are introduced here.
            await db.ExecuteAsync(new CommandDefinition("""
                DECLARE @now DATETIMEOFFSET(7)=SYSUTCDATETIME(),@created DATETIMEOFFSET(7)=DATEADD(MINUTE,-5,SYSUTCDATETIME());
                DECLARE @version BINARY(8)=(SELECT CONVERT(BINARY(8),Version) FROM dbo.LabRequests WHERE OrganizationId=@orgA AND RequestId=@requestA);
                DECLARE @versionB BINARY(8)=(SELECT CONVERT(BINARY(8),Version) FROM dbo.LabRequests WHERE OrganizationId=@orgB AND RequestId=@requestB);
                INSERT dbo.PrivateDocuments(Id,StorageScope,OrganizationId,OwnerUserId,SourceRequestId,SourceVersion,FileName,ContentType,
                    State,SizeBytes,Sha256,CreatedAt,ExpiresAt)
                VALUES(@readyDoc,@storageScope,@orgA,@userA,@requestA,@version,N'fixture.pdf','application/pdf',1,10,CONVERT(BINARY(32),0),@created,DATEADD(HOUR,2,@now));
                INSERT dbo.PdfReportJobs(Id,StorageScope,OrganizationId,OwnerUserId,RequestId,SourceVersion,Locale,State,AttemptCount,DispatchAfter,DocumentId,ErrorCode,CreatedAt,ExpiresAt)
                VALUES
                    (@pending,@storageScope,@orgA,@userA,@requestA,@version,'es-ES','Pending',0,DATEADD(HOUR,1,@now),NULL,NULL,@created,DATEADD(HOUR,2,@now)),
                    (@completed,@storageScope,@orgA,@userA,@requestA,@version,'en-US','Completed',1,@now,@readyDoc,NULL,@created,DATEADD(HOUR,2,@now)),
                    (@failed,@storageScope,@orgA,@userA,@requestA,@version,'es-ES','Failed',1,@now,NULL,'RAW_PRIVATE_ERROR_SENTINEL',@created,DATEADD(HOUR,2,@now)),
                    (@otherOwner,@storageScope,@orgA,@userB,@requestA,@version,'es-ES','Pending',0,DATEADD(HOUR,1,@now),NULL,NULL,@created,DATEADD(HOUR,2,@now)),
                    (@otherOrg,@storageScope,@orgB,@userA,@requestB,@versionB,'es-ES','Pending',0,DATEADD(HOUR,1,@now),NULL,NULL,@created,DATEADD(HOUR,2,@now)),
                    (@otherStorage,NEWID(),@orgA,@userA,@requestA,@version,'es-ES','Pending',0,DATEADD(HOUR,1,@now),NULL,NULL,@created,DATEADD(HOUR,2,@now)),
                    (@expired,@storageScope,@orgA,@userA,@requestA,@version,'es-ES','Failed',1,@now,NULL,'PDF_JOB_FAILED',DATEADD(DAY,-2,@now),DATEADD(DAY,-1,@now));
                INSERT dbo.ExportRequests(RequestId,UserId,OrganizationId,AccessMask,TableKey,Format,Status,FileName,ErrorMessage,CreatedAt,ExpiresAt,DispatchAfter)
                VALUES
                    (@ownExport,@userA,@orgA,1,N'LabRequests',N'csv',N'Pending',NULL,NULL,@created,NULL,DATEADD(HOUR,1,@now)),
                    (@notesExport,@userA,@orgA,6,N'LabRequests',N'xlsx',N'Completed',N'LabRequests-'+LOWER(REPLACE(CONVERT(NVARCHAR(36),@notesExport),N'-',N''))+N'.xlsx',NULL,@created,DATEADD(HOUR,2,@now),@now),
                    (@failedExport,@userA,@orgA,2,N'LabRequests',N'csv',N'Failed',NULL,N'RAW_PRIVATE_ERROR_SENTINEL',@created,NULL,@now),
                    (@expiredExport,@userA,@orgA,2,N'LabRequests',N'csv',N'Completed',NULL,NULL,DATEADD(DAY,-2,@now),DATEADD(DAY,-1,@now),@now),
                    (@otherExport,@userB,@orgA,1,N'LabRequests',N'csv',N'Pending',NULL,NULL,@created,NULL,DATEADD(HOUR,1,@now)),
                    (@otherOrgExport,@userA,@orgB,2,N'LabRequests',N'csv',N'Pending',NULL,NULL,@created,NULL,DATEADD(HOUR,1,@now)),
                    (@global,@userA,NULL,0,N'WeatherForecasts',N'csv',N'Pending',NULL,NULL,@created,NULL,DATEADD(HOUR,1,@now));
                """,new{orgA,orgB,userA,userB,requestA,requestB,storageScope,readyDoc,pending,completed,failed,otherOwner,otherOrg,otherStorage,expired,
                    ownExport,notesExport,failedExport,expiredExport,otherExport,otherOrgExport,global},cancellationToken:token));
            using(var unauthenticated=await anonymous.GetAsync(Route(orgA),token))Assert.Equal(HttpStatusCode.Unauthorized,unauthenticated.StatusCode);
            using(var foreign=await b.GetAsync(Route(orgB),token))Assert.Equal(HttpStatusCode.NotFound,foreign.StatusCode);
            using(var invalid=await a.GetAsync(Route(orgA)+"?pageSize=101",token))Assert.Equal(HttpStatusCode.BadRequest,invalid.StatusCode);
            var rows=new List<OrganizationJobItem>();
            for(var page=1;page<=3;page++)
            {
                var result=await List(a,orgA,page,2,token);Assert.Equal(6,result.TotalCount);Assert.Equal(2,result.Items.Count);rows.AddRange(result.Items);
            }
            Assert.Equal(6,rows.Select(x=>x.Id).Distinct().Count());
            Assert.Equal(new[]{pending,completed,failed,ownExport,notesExport,failedExport}.Order(),rows.Select(x=>x.Id).Order());
            Assert.True(rows.Single(x=>x.Id==pending).CanCancel);
            Assert.True(rows.Single(x=>x.Id==completed).CanDownload);
            Assert.True(rows.Single(x=>x.Id==notesExport).CanDownload);
            Assert.All(rows,x=>Assert.False(x.CanRetry));
            Assert.Equal("PDF_JOB_FAILED",rows.Single(x=>x.Id==failed).ErrorCode);
            Assert.Equal("EXPORT_FAILED",rows.Single(x=>x.Id==failedExport).ErrorCode);
            var otherRows=await List(b,orgA,1,20,token);Assert.Equal(2,otherRows.TotalCount);Assert.Equal(new[]{otherOwner,otherExport}.Order(),otherRows.Items.Select(x=>x.Id).Order());Assert.All(otherRows.Items,x=>Assert.False(x.CanCancel));
            var secondRows=await List(a,orgB,1,20,token);Assert.Equal(2,secondRows.TotalCount);Assert.Equal(new[]{otherOrg,otherOrgExport}.Order(),secondRows.Items.Select(x=>x.Id).Order());
            using(var wrongOwner=await a.DeleteAsync(Cancel(orgA,otherOwner),token))Assert.Equal(HttpStatusCode.NotFound,wrongOwner.StatusCode);
            using(var wrongOrganization=await a.DeleteAsync(Cancel(orgA,otherOrg),token))Assert.Equal(HttpStatusCode.NotFound,wrongOrganization.StatusCode);
            using(var terminal=await a.DeleteAsync(Cancel(orgA,completed),token))Assert.Equal(HttpStatusCode.Conflict,terminal.StatusCode);
            var cancelResponses=await Task.WhenAll(a.DeleteAsync(Cancel(orgA,pending),token),a.DeleteAsync(Cancel(orgA,pending),token));
            try{Assert.All(cancelResponses,x=>Assert.Equal(HttpStatusCode.NoContent,x.StatusCode));}finally{foreach(var response in cancelResponses)response.Dispose();}
            var cancelled=(await List(a,orgA,1,20,token)).Items.Single(x=>x.Id==pending);Assert.Equal("cancelled",cancelled.State);Assert.False(cancelled.CanCancel);
            await Revoke(db,orgA,roleA,"requests.notes.read",token);
            var withoutNotes=await List(a,orgA,1,20,token);Assert.Equal(5,withoutNotes.TotalCount);Assert.DoesNotContain(withoutNotes.Items,x=>x.Id==notesExport);
            using(var noNotesDownload=await a.GetAsync($"/api/organizations/{orgA}/datatable/exports/{notesExport}/download",token))Assert.Equal(HttpStatusCode.Forbidden,noNotesDownload.StatusCode);
            await Revoke(db,orgA,roleA,"requests.read",token);
            var ownOnly=await List(a,orgA,1,20,token);Assert.Equal(1,ownOnly.TotalCount);Assert.Equal(ownExport,Assert.Single(ownOnly.Items).Id);
            await Grant(db,orgA,roleA,"requests.read",token);await Grant(db,orgA,roleA,"requests.notes.read",token);
            await Revoke(db,orgA,roleA,"documents.read",token);
            var noDocs=await List(a,orgA,1,20,token);Assert.Equal(3,noDocs.TotalCount);Assert.All(noDocs.Items,x=>Assert.Equal("grid-export",x.Kind));
            await Grant(db,orgA,roleA,"documents.read",token);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.PrivateDocuments SET CreatedAt=DATEADD(HOUR,-2,SYSUTCDATETIME()),ExpiresAt=DATEADD(HOUR,-1,SYSUTCDATETIME()) WHERE Id=@readyDoc",new{readyDoc},cancellationToken:token));
            Assert.False((await List(a,orgA,1,20,token)).Items.Single(x=>x.Id==completed).CanDownload);
            await Revoke(db,orgA,roleA,"jobs.read",token);
            using(var noJobs=await a.GetAsync(Route(orgA),token))Assert.Equal(HttpStatusCode.Forbidden,noJobs.StatusCode);
            await Grant(db,orgA,roleA,"jobs.read",token);

            // Actual SQL authorization fence: start while the grant exists, block on the shared
            // organization update lock, revoke jobs.manage under it, and ensure the stale request
            // cannot mutate the feature job. The repository call intentionally bypasses preflight.
            var queuedId=Guid.NewGuid();
            // Valid durable pending fixture, deferred before insertion so dispatcher timing cannot
            // race the test. The browser test separately creates this kind through the real POST.
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT dbo.PdfReportJobs(Id,StorageScope,OrganizationId,OwnerUserId,RequestId,SourceVersion,Locale,State,AttemptCount,DispatchAfter,CreatedAt,ExpiresAt)
                SELECT @queuedId,StorageScope,OrganizationId,OwnerUserId,RequestId,SourceVersion,'es-ES','Pending',0,
                    DATEADD(HOUR,1,SYSUTCDATETIME()),SYSUTCDATETIME(),DATEADD(HOUR,2,SYSUTCDATETIME())
                FROM dbo.PdfReportJobs WHERE Id=@pending AND OrganizationId=@orgA AND OwnerUserId=@userA;
                """,new{queuedId,pending,orgA,userA},cancellationToken:token));
            var repository=serviceScope.ServiceProvider.GetRequiredService<IOrganizationJobPanelRepository>();
            var blockingSession=await db.QuerySingleAsync<int>(new CommandDefinition("SELECT @@SPID",cancellationToken:token));
            await using(var tx=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition("SELECT Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@orgA",new{orgA},transaction:tx,cancellationToken:token));
                var action=repository.CancelPdfAsync(orgA,userA,queuedId,token);
                bool denied;
                try
                {
                    var waiting=false;
                    for(var poll=0;poll<50;poll++)
                    {
                        if(await db.QuerySingleAsync<bool>(new CommandDefinition("SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id=@blockingSession) THEN 1 ELSE 0 END AS BIT)",new{blockingSession},transaction:tx,cancellationToken:token))){waiting=true;break;}
                        if(action.IsCompleted)break;
                        await Task.Delay(TimeSpan.FromMilliseconds(100),token);
                    }
                    Assert.True(waiting);Assert.False(action.IsCompleted);
                    await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@orgA AND RoleId=@roleA AND PermissionCode='jobs.manage'",new{orgA,roleA},transaction:tx,cancellationToken:token));
                }
                finally{await tx.CommitAsync(CancellationToken.None);denied=(await action).IsFailure;}
                Assert.True(denied);
            }
            var deniedRow=(await List(a,orgA,1,20,token)).Items.Single(x=>x.Id==queuedId);Assert.Equal("pending",deniedRow.State);Assert.False(deniedRow.CanCancel);
            using(var noManage=await a.DeleteAsync(Cancel(orgA,queuedId),token))Assert.Equal(HttpStatusCode.Forbidden,noManage.StatusCode);
            await Grant(db,orgA,roleA,"jobs.manage",token);
            using(var authorized=await a.DeleteAsync(Cancel(orgA,queuedId),token))Assert.Equal(HttpStatusCode.NoContent,authorized.StatusCode);
            Assert.Equal("cancelled",(await List(a,orgA,1,20,token)).Items.Single(x=>x.Id==queuedId).State);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.ExportRequests WHERE RequestId=@global AND UserId=@userA AND OrganizationId IS NULL",new{global,userA},cancellationToken:CancellationToken.None));
            foreach(var org in new[]{orgA,orgB}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.PdfReportJobs WHERE OrganizationId=@org; DELETE dbo.PrivateDocuments WHERE OrganizationId=@org;
                    DELETE dbo.ExportRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org; DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@org; DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRbacAudit WHERE OrganizationId=@org; DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org; DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org; DELETE dbo.Organizations WHERE Id=@org;
                    """,new{org},cancellationToken:CancellationToken.None));
            if(Directory.Exists(storage))Directory.Delete(storage,true);
        }
    }

    private static string Route(long org)=>$"/api/organizations/{org}/jobs";
    private static string Cancel(long org,Guid id)=>$"{Route(org)}/pdf-report/{id}";
    private static async Task<OrganizationJobPage> List(HttpClient client,long org,int page,int size,CancellationToken token)
    {
        using var response=await client.GetAsync($"{Route(org)}?page={page}&pageSize={size}",token);Assert.Equal(HttpStatusCode.OK,response.StatusCode);Assert.True(response.Headers.CacheControl?.NoStore);
        var payload=await response.Content.ReadAsStringAsync(token);Assert.DoesNotContain("RAW_PRIVATE_ERROR_SENTINEL",payload);Assert.DoesNotContain("filePath",payload,StringComparison.OrdinalIgnoreCase);
        var dto=System.Text.Json.JsonSerializer.Deserialize<OrganizationJobPage>(payload,new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));Assert.NotNull(dto);return dto;
    }
    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        using var response=await client.PostAsJsonAsync("/api/auth/register",new RegisterRequest($"jobs-fixture-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Jobs","Fixture"),token);
        Assert.Equal(HttpStatusCode.Created,response.StatusCode);var auth=await response.Content.ReadFromJsonAsync<AuthResponse>(token);Assert.NotNull(auth);client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);return auth.User.Id;
    }
    private static Task<long> Organization(SqlConnection db,CancellationToken token)=>db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT inserted.Id VALUES(@name,1)",new{name="Jobs fixture-"+Guid.NewGuid().ToString("N")},cancellationToken:token));
    private static async Task<long> Role(SqlConnection db,long org,int actor,string[] permissions,CancellationToken token)
    {
        var role=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT inserted.RoleId VALUES(@org,@name)",new{org,name="Jobs role-"+Guid.NewGuid().ToString("N")},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationMemberships VALUES(@org,@actor,1);INSERT dbo.OrganizationMembershipRoles VALUES(@org,@actor,@role);",new{org,actor,role},cancellationToken:token));
        foreach(var permission in permissions)await Grant(db,org,role,permission,token);
        return role;
    }
    private static Task Grant(SqlConnection db,long org,long role,string permission,CancellationToken token)=>db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,@permission)",new{org,role,permission},cancellationToken:token));
    private static Task Revoke(SqlConnection db,long org,long role,string permission,CancellationToken token)=>db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org AND RoleId=@role AND PermissionCode=@permission",new{org,role,permission},cancellationToken:token));
    private static async Task<long> Request(SqlConnection db,long org,int actor,CancellationToken token)
    {
        var request=await db.QuerySingleAsync<long>(new CommandDefinition("""
            INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
            OUTPUT inserted.RequestId VALUES(@org,N'Neutral fixture',NULL,'draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME());
            """,new{org,actor},cancellationToken:token));
        await db.ExecuteAsync(new CommandDefinition("INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@org,@request,1,N'Fixture line')",new{org,request},cancellationToken:token));return request;
    }
}
