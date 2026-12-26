using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Documents.Contracts;
using Modules.LabRequests.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Interaction between context-aware writes and traceability. Disposable SQL/HTTP only.</summary>
public sealed class LabRequestTraceContextLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task ClosedAndRevokedContextsDenyTraceWritesOnEitherEndpointButKeepLegacyRead()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = Path.Combine(Path.GetTempPath(), "arquitectura-trace-context-" + Guid.NewGuid().ToString("N"));
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "true");
            builder.UseSetting("Documents:Storage:RootDirectory", storage);
            builder.UseSetting("LabRequests:Outbox:Enabled", "false");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var client = factory.CreateClient();
        using var authResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"trace-context-{Guid.NewGuid():N}@example.invalid", Guid.NewGuid().ToString("N")+"Aa1!", "Trace", "Fixture"), token);
        authResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await authResponse.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var actor = auth.User.Id;
        var cs=Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        await using var db = new SqlConnection(cs);
        await db.OpenAsync(token);
        var org = await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name="Trace context "+Guid.NewGuid().ToString("N") }, cancellationToken:token));
        try
        {
            // Fixed SQL fixture includes two grants and two open periods. Mutated later through the common org lock.
            var rows = (await db.QueryAsync<Seed>(new CommandDefinition("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @Role BIGINT,@BranchA BIGINT,@BranchB BIGINT,@CenterA BIGINT,@CenterB BIGINT,@Year BIGINT,@Open BIGINT,@Close BIGINT;
                INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES(@org,@actor,1);
                INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(@org,'Trace writer');SET @Role=SCOPE_IDENTITY();
                INSERT dbo.OrganizationMembershipRoles VALUES(@org,@actor,@Role);
                INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) VALUES
                  (@org,@Role,'requests.read'),(@org,@Role,'requests.write'),(@org,@Role,'requests.notes.read'),(@org,@Role,'documents.read'),(@org,@Role,'documents.write');
                INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(@org,'Granted');SET @BranchA=SCOPE_IDENTITY();
                INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(@org,'To revoke');SET @BranchB=SCOPE_IDENTITY();
                INSERT dbo.OrganizationBranchMembers(OrganizationId,BranchId,UserId) VALUES(@org,@BranchA,@actor),(@org,@BranchB,@actor);
                INSERT dbo.OrganizationWorkCenters(OrganizationId,BranchId,Name) VALUES(@org,@BranchA,'A');SET @CenterA=SCOPE_IDENTITY();
                INSERT dbo.OrganizationWorkCenters(OrganizationId,BranchId,Name) VALUES(@org,@BranchB,'B');SET @CenterB=SCOPE_IDENTITY();
                INSERT dbo.OrganizationFiscalYears(OrganizationId,Name,StartsOn,EndsOn) VALUES(@org,'FY','20270101','20271231');SET @Year=SCOPE_IDENTITY();
                INSERT dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,Name,StartsOn,EndsOn,IsClosed)
                    VALUES(@org,@Year,'Open','20270101','20270131',0);SET @Open=SCOPE_IDENTITY();
                INSERT dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,Name,StartsOn,EndsOn,IsClosed)
                    VALUES(@org,@Year,'To close','20270201','20270228',0);SET @Close=SCOPE_IDENTITY();
                INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES
                   (@org,'Legacy fixture','draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME()),
                   (@org,'Open fixture','draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME()),
                   (@org,'Close fixture','draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME()),
                   (@org,'Revoke fixture','draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME());
                INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text])
                   SELECT OrganizationId,RequestId,1,'Trace fixture' FROM dbo.LabRequests WHERE OrganizationId=@org;
                INSERT dbo.LabRequestWorkContexts(OrganizationId,RequestId,BranchId,WorkCenterId,FiscalYearId,PeriodId,DocumentDate)
                   SELECT @org,RequestId,CASE WHEN Subject='Revoke fixture' THEN @BranchB ELSE @BranchA END,
                     CASE WHEN Subject='Revoke fixture' THEN @CenterB ELSE @CenterA END,@Year,
                     CASE WHEN Subject='Close fixture' THEN @Close ELSE @Open END,
                     CASE WHEN Subject='Close fixture' THEN CONVERT(DATE,'20270203') ELSE CONVERT(DATE,'20270103') END
                   FROM dbo.LabRequests WHERE OrganizationId=@org AND Subject<>'Legacy fixture';
                COMMIT TRANSACTION;
                SELECT Subject,RequestId,CONVERT(VARCHAR(16),CONVERT(BINARY(8),Version),2) AS Version
                  FROM dbo.LabRequests WHERE OrganizationId=@org;
                """,new{org,actor},cancellationToken:token))).ToDictionary(row=>row.Subject);
            var legacy=rows["Legacy fixture"];var open=rows["Open fixture"];var closed=rows["Close fixture"];var revoked=rows["Revoke fixture"];
            string Route(Seed row)=>$"/api/organizations/{org}/lab-requests/{row.RequestId}";
            async Task<LabRequestTraceDto> ReadTrace(Seed row)
            {
                using var response=await client.GetAsync(Route(row)+"/trace",token);
                response.StatusCode.Should().Be(HttpStatusCode.OK,"legacy read remains organization-authorized");
                return (await response.Content.ReadFromJsonAsync<LabRequestTraceDto>(token))!;
            }
            async Task<Guid> Upload(string name)
            {
                using var data=new StringContent("Item,Value\nAlpha,1");data.Headers.ContentType=new MediaTypeHeaderValue("text/csv");
                using var response=await client.PostAsync($"/api/documents/{org}?fileName={name}",data,token);
                response.StatusCode.Should().Be(HttpStatusCode.Created);
                return (await response.Content.ReadFromJsonAsync<DocumentDto>(token))!.Id;
            }
            async Task<(string Name,int Status,string? Code)> Observe(string name,Task<HttpResponseMessage> task)
            {
                using var response=await task;
                var body=await response.Content.ReadAsStringAsync(token);
                using var json=JsonDocument.Parse(body);
                return (name,(int)response.StatusCode,json.RootElement.TryGetProperty("code",out var code)?code.GetString():null);
            }
            Task<HttpResponseMessage> Link(Seed source,Seed target,string kind)=>
                client.PostAsJsonAsync(Route(source)+"/links/"+target.RequestId,new LinkLabRequestBody(kind,source.Version,target.Version),token);
            Task<HttpResponseMessage> Attach(Seed source,Guid doc)=>
                client.PostAsJsonAsync(Route(source)+"/attachments/"+doc,new AttachLabRequestBody(source.Version),token);
            foreach(var row in rows.Values)
            {
                var before=await ReadTrace(row);before.CanLink.Should().BeTrue();before.CanAttach.Should().BeTrue();
            }
            await db.ExecuteAsync(new CommandDefinition("""
                SET XACT_ABORT ON; BEGIN TRANSACTION;
                DECLARE @Lock BIGINT; SELECT @Lock=Id FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@org;
                UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=1 WHERE OrganizationId=@org AND Name='To close';
                DELETE m FROM dbo.OrganizationBranchMembers m JOIN dbo.OrganizationBranches b ON b.OrganizationId=m.OrganizationId AND b.BranchId=m.BranchId
                 WHERE m.OrganizationId=@org AND m.UserId=@actor AND b.Name='To revoke';
                COMMIT TRANSACTION;
                """,new{org,actor},cancellationToken:token));

            var closedTrace=await ReadTrace(closed);var revokedTrace=await ReadTrace(revoked);
            var deniedClosed=await Upload("closed.csv");var deniedRevoked=await Upload("revoked.csv");var allowed=await Upload("allowed.csv");
            // Collect outcomes first so the same test demonstrates every bypass against the unfixed SQL.
            var observed=new List<(string Name,int Status,string? Code)>
            {
                await Observe("source closed",Link(closed,legacy,"related")),
                await Observe("target closed",Link(legacy,closed,"predecessor")),
                await Observe("source revoked",Link(revoked,legacy,"related")),
                await Observe("target revoked",Link(legacy,revoked,"predecessor")),
                await Observe("attach closed",Attach(closed,deniedClosed)),
                await Observe("attach revoked",Attach(revoked,deniedRevoked)),
                await Observe("open link",Link(open,legacy,"related")),
                await Observe("open attach",Attach(open,allowed))
            };
            var expected=new []{
                ("source closed",409,"LAB_REQUEST_CONFLICT"),("target closed",409,"LAB_REQUEST_CONFLICT"),
                ("source revoked",403,"ORGANIZATION_FORBIDDEN"),("target revoked",403,"ORGANIZATION_FORBIDDEN"),
                ("attach closed",409,"LAB_REQUEST_CONFLICT"),("attach revoked",403,"ORGANIZATION_FORBIDDEN"),
                ("open link",200,(string?)null),("open attach",200,(string?)null)
            };
            observed.Should().Equal(expected,"all writes must recheck the operational context under the org lock");
            closedTrace.CanLink.Should().BeFalse();closedTrace.CanAttach.Should().BeFalse();
            revokedTrace.CanLink.Should().BeFalse();revokedTrace.CanAttach.Should().BeFalse();
            (await ReadTrace(closed)).Links.Should().BeEmpty();
            (await ReadTrace(closed)).Attachments.Should().BeEmpty();
            (await ReadTrace(revoked)).Links.Should().BeEmpty();
            (await ReadTrace(revoked)).Attachments.Should().BeEmpty();
            var allowedTrace=await ReadTrace(open);
            allowedTrace.Links.Should().ContainSingle();allowedTrace.Attachments.Should().ContainSingle().Which.Id.Should().Be(allowed);

            // Reopening genuinely restores write access to the prior closed request.
            await db.ExecuteAsync(new CommandDefinition("""
                SET XACT_ABORT ON; BEGIN TRANSACTION;
                DECLARE @Lock BIGINT; SELECT @Lock=Id FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@org;
                UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=0 WHERE OrganizationId=@org AND Name='To close';
                COMMIT TRANSACTION;
                """,new{org},cancellationToken:token));
            (await ReadTrace(closed)).CanLink.Should().BeTrue();
            (await Observe("reopen link",Link(legacy,closed,"predecessor"))).Status.Should().Be(200);
            (await Observe("reopen attach",Attach(closed,deniedClosed))).Status.Should().Be(200);
            // Revocation and closure are serialized with a pending write, not just preflighted.
            await using(var transaction=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition("SELECT Id FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@org",new{org},transaction,cancellationToken:token));
                var pending=Link(legacy,closed,"replacement");
                await using var observer=new SqlConnection(cs);
                await observer.OpenAsync(token);
                var blocked=false;
                for(var attempt=0;attempt<100&&!pending.IsCompleted;attempt++)
                {
                    blocked=await observer.QuerySingleAsync<bool>(new CommandDefinition(
                        "SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id=@session) THEN 1 ELSE 0 END AS BIT)",
                        new{session=db.ServerProcessId},cancellationToken:token));
                    if(blocked)break;
                    await Task.Delay(TimeSpan.FromMilliseconds(50),token);
                }
                await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=1 WHERE OrganizationId=@org AND Name='To close'",
                    new{org},transaction,cancellationToken:token));
                await transaction.CommitAsync(token);
                var raced=await Observe("concurrent close",pending);
                blocked.Should().BeTrue("the trace mutation must wait for the same organization lock");
                raced.Status.Should().Be(409);raced.Code.Should().Be("LAB_REQUEST_CONFLICT");
            }
            // Granting again restores lawful mutation without widening the legacy read model.
            await db.ExecuteAsync(new CommandDefinition("""
                SET XACT_ABORT ON; BEGIN TRANSACTION;
                DECLARE @Lock BIGINT; SELECT @Lock=Id FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@org;
                INSERT dbo.OrganizationBranchMembers(OrganizationId,BranchId,UserId)
                    SELECT OrganizationId,BranchId,@actor FROM dbo.OrganizationBranches WHERE OrganizationId=@org AND Name='To revoke';
                COMMIT TRANSACTION;
                """,new{org,actor},cancellationToken:token));
            (await ReadTrace(revoked)).CanLink.Should().BeTrue();
            (await Observe("grant link",Link(legacy,revoked,"predecessor"))).Status.Should().Be(200);
            (await Observe("grant attach",Attach(revoked,deniedRevoked))).Status.Should().Be(200);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.PrivateDocuments WHERE OrganizationId=@org;
                DELETE dbo.LabRequestLinks WHERE OrganizationId=@org;
                DELETE dbo.LabRequestWorkContexts WHERE OrganizationId=@org;
                DELETE dbo.LabRequestLines WHERE OrganizationId=@org;
                DELETE dbo.LabRequests WHERE OrganizationId=@org;
                DELETE dbo.OrganizationFiscalPeriods WHERE OrganizationId=@org;
                DELETE dbo.OrganizationFiscalYears WHERE OrganizationId=@org;
                DELETE dbo.OrganizationWorkCenters WHERE OrganizationId=@org;
                DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@org;
                DELETE dbo.OrganizationBranches WHERE OrganizationId=@org;
                DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                DELETE dbo.Organizations WHERE Id=@org;
                """,new{org},cancellationToken:token));
            if(Directory.Exists(storage))Directory.Delete(storage,true);
        }
    }

    private sealed record Seed(string Subject,long RequestId,string Version);
}
