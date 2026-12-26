using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.LabRequests.Contracts;
using Modules.Organizations.Contracts;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class WorkContextLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task WorkContextsAreScopedAndClosedPeriodsBlockNewWrites()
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
        int aId = await Register(a, token), bId = await Register(b, token);
        await using var db = new SqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
        await db.OpenAsync(token);
        var first = await CreateOrg(db, token);
        var second = await CreateOrg(db, token);
        try
        {
            var aRole=await SeedRole(db,first,"Admin",[ManageRoles,ReadRequests,WriteRequests,ReadRequestNotes],token);
            var bRole=await SeedRole(db,first,"Reader",[ReadRequests],token);
            var foreignRole=await SeedRole(db,second,"Foreign",[ManageRoles,ReadRequests],token);
            await SeedMember(db,first,aId,aRole,token);
            await SeedMember(db,first,bId,bRole,token);
            await SeedMember(db,second,bId,foreignRole,token);
            async Task<WorkContextDto> Mutate(WorkContextMutation command)
            {
                using var response=await a.PostAsJsonAsync(Path(first,"work-context"),command,token);
                response.StatusCode.Should().Be(HttpStatusCode.OK,await response.Content.ReadAsStringAsync(token));
                return (await response.Content.ReadFromJsonAsync<WorkContextDto>(token))!;
            }
            var empty=await Mutate(new("branch","Central"));
            var branch=empty.Branches.Single().BranchId;
            empty.Branches.Single().CanUse.Should().BeTrue();
            var center=(await Mutate(new("center","Office",BranchId:branch))).Centers.Single().WorkCenterId;
            var year=(await Mutate(new("year","FY",StartsOn:new DateOnly(2027,1,1),EndsOn:new DateOnly(2027,12,31)))).Years.Single().FiscalYearId;
            var period=(await Mutate(new("period","Jan",FiscalYearId:year,StartsOn:new DateOnly(2027,1,1),EndsOn:new DateOnly(2027,1,31)))).Periods.Single().PeriodId;
            await Status(a.PostAsJsonAsync(Path(first,"work-context"),new WorkContextMutation("year","Overlap",StartsOn:new DateOnly(2027,12,31),EndsOn:new DateOnly(2028,1,1)),token),HttpStatusCode.Conflict);
            await Status(a.GetAsync(Path(second,"work-context"),token),HttpStatusCode.NotFound);
            await Status(b.PostAsJsonAsync(Path(first,"work-context"),new WorkContextMutation("branch","Unauthorized"),token),HttpStatusCode.Forbidden);
            using(var response=await b.GetAsync(Path(first,"work-context"),token))
                (await response.Content.ReadFromJsonAsync<WorkContextDto>(token))!.Branches.Should().BeEmpty();
            await Mutate(new("grant",BranchId:branch,TargetUserId:bId));
            using(var response=await b.GetAsync(Path(first,"work-context"),token))
                (await response.Content.ReadFromJsonAsync<WorkContextDto>(token))!.Branches.Should().ContainSingle();
            await Mutate(new("revoke",BranchId:branch,TargetUserId:bId));
            using(var response=await b.GetAsync(Path(first,"work-context"),token))
                (await response.Content.ReadFromJsonAsync<WorkContextDto>(token))!.Branches.Should().BeEmpty();
            var requestId=await db.QuerySingleAsync<long>(new CommandDefinition("""
                INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                OUTPUT INSERTED.RequestId VALUES(@org,'Context fixture','draft',@user,@user,SYSUTCDATETIME(),SYSUTCDATETIME());
                """,new{org=first,user=aId},cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@org,@request,1,'Context fixture line')",
                new{org=first,request=requestId},cancellationToken:token));
            var version=await db.QuerySingleAsync<string>(new CommandDefinition("""
                SELECT CONVERT(VARCHAR(16),CONVERT(BINARY(8),Version),2) FROM dbo.LabRequests WHERE OrganizationId=@org AND RequestId=@id
                """,new{org=first,id=requestId},cancellationToken:token));
            var assign=new WorkContextMutation("assign",BranchId:branch,WorkCenterId:center,FiscalYearId:year,PeriodId:period,
                RequestId:requestId.ToString(System.Globalization.CultureInfo.InvariantCulture),DocumentDate:new DateOnly(2027,1,3),ExpectedVersion:version);
            await Mutate(new("close",FiscalYearId:year,PeriodId:period));
            await Status(a.PostAsJsonAsync(Path(first,"work-context"),assign,token),HttpStatusCode.Conflict);
            await Mutate(new("reopen",FiscalYearId:year,PeriodId:period));
            (await Mutate(assign)).Assignments.Should().ContainSingle();
            await Status(a.PostAsJsonAsync(Path(first,"work-context"),assign,token),HttpStatusCode.Conflict);
            var current=await db.QuerySingleAsync<string>(new CommandDefinition("SELECT CONVERT(VARCHAR(16),CONVERT(BINARY(8),Version),2) FROM dbo.LabRequests WHERE OrganizationId=@org AND RequestId=@id",new{org=first,id=requestId},cancellationToken:token));
            // Hold the exact common lock, start a real HTTP submit, observe its lock wait,
            // then close the period before release. It must not trust a stale preflight.
            await using(var transaction=(SqlTransaction)await db.BeginTransactionAsync(token))
            {
                await db.QuerySingleAsync<long>(new CommandDefinition("SELECT Id FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@org",new{org=first},transaction,cancellationToken:token));
                using var submit=new HttpRequestMessage(HttpMethod.Post,Path(first,$"lab-requests/{requestId}/submit"))
                    {Content=JsonContent.Create(new SubmitLabRequestBody(current))};
                submit.Headers.Add("Idempotency-Key","context-test");
                var pending=a.SendAsync(submit,token);
                await using var observation=new SqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
                await observation.OpenAsync(token);
                var blocked=false;
                for(var attempt=0;attempt<100;attempt++)
                {
                    blocked=await observation.QuerySingleAsync<bool>(new CommandDefinition(
                        "SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM sys.dm_exec_requests WHERE blocking_session_id=@blocker) THEN 1 ELSE 0 END AS BIT)",new{blocker=db.ServerProcessId},cancellationToken:token));
                    if(blocked)break;
                    await Task.Delay(TimeSpan.FromMilliseconds(50),token);
                }
                // Same atomic fence as the admin close procedure.
                await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=1 WHERE OrganizationId=@org AND PeriodId=@period",new{org=first,period=long.Parse(period,System.Globalization.CultureInfo.InvariantCulture)},transaction,cancellationToken:token));
                await transaction.CommitAsync(token);
                await Status(pending,HttpStatusCode.Conflict);
                blocked.Should().BeTrue();
            }
            await Mutate(new("reopen",FiscalYearId:year,PeriodId:period));
            await Mutate(new("close",FiscalYearId:year,PeriodId:period));
            using(var detail=await a.GetAsync(Path(first,$"lab-requests/{requestId}"),token))
            {
                detail.StatusCode.Should().Be(HttpStatusCode.OK);
                using var json=System.Text.Json.JsonDocument.Parse(await detail.Content.ReadAsStringAsync(token));
                json.RootElement.GetProperty("canSubmit").GetBoolean().Should().BeFalse();
            }
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.OrganizationWorkContextAudit WHERE OrganizationId=@org AND Action IN ('close','reopen')",new{org=first},cancellationToken:token))).Should().Be(4);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationWorkContextAudit WHERE OrganizationId IN (@first,@second);
                DELETE dbo.LabRequestWorkContexts WHERE OrganizationId IN (@first,@second);
                DELETE dbo.LabRequestLines WHERE OrganizationId IN (@first,@second);
                DELETE dbo.LabRequests WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationFiscalPeriods WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationFiscalYears WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationWorkCenters WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationBranchMembers WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationBranches WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationRoles WHERE OrganizationId IN (@first,@second);
                DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (@first,@second);
                DELETE dbo.Organizations WHERE Id IN (@first,@second);
                """,new{first,second},cancellationToken:token));
        }
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task SeriesIssuesAtomicallyAndNeverResetsOrDuplicates()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("LabRequests:Outbox:Enabled","false");
            builder.UseSetting("RateLimiting:read:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:write:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        var aId = await Register(a, token);
        var bId = await Register(b, token);
        await using var db = new SqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
        await db.OpenAsync(token);
        var org = await CreateOrg(db, token);
        var trigger = "TR_Series_Fixture_" + Guid.NewGuid().ToString("N");
        try
        {
            var aRole=await SeedRole(db,org,"Series administrator",[ManageRoles,ReadRequests,WriteRequests],token);
            var bRole=await SeedRole(db,org,"Submitter",[ReadRequests,WriteRequests],token);
            await SeedMember(db,org,aId,aRole,token);
            await SeedMember(db,org,bId,bRole,token);
            var branch=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationBranches(OrganizationId,Name) OUTPUT INSERTED.BranchId VALUES(@org,'Fixture')",new{org},cancellationToken:token));
            var center=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationWorkCenters(OrganizationId,BranchId,Name) OUTPUT INSERTED.WorkCenterId VALUES(@org,@branch,'Office')",new{org,branch},cancellationToken:token));
            var year=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationFiscalYears(OrganizationId,Name,StartsOn,EndsOn) OUTPUT INSERTED.FiscalYearId VALUES(@org,'FY','20270101','20271231')",new{org},cancellationToken:token));
            var period=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,Name,StartsOn,EndsOn,IsClosed) OUTPUT INSERTED.PeriodId VALUES(@org,@year,'Jan','20270101','20270131',0)",new{org,year},cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationBranchMembers VALUES(@org,@branch,@aId),(@org,@branch,@bId)",new{org,branch,aId,bId},cancellationToken:token));
            async Task<(long Id,string Version)> Draft(int actor)
            {
                var id = await db.QuerySingleAsync<long>(new CommandDefinition("""
                    INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                    OUTPUT INSERTED.RequestId VALUES(@org,'Series request','draft',@actor,@actor,SYSUTCDATETIME(),SYSUTCDATETIME())
                    """,new{org,actor},cancellationToken:token));
                await db.ExecuteAsync(new CommandDefinition("""
                    INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@org,@id,1,'Line');
                    INSERT dbo.LabRequestWorkContexts VALUES(@org,@id,@branch,@center,@year,@period,'20270103');
                    """,new{org,id,branch,center,year,period},cancellationToken:token));
                var version = await db.QuerySingleAsync<string>(new CommandDefinition("SELECT CONVERT(VARCHAR(16),CONVERT(BINARY(8),Version),2) FROM dbo.LabRequests WHERE OrganizationId=@org AND RequestId=@id",new{org,id},cancellationToken:token));
                return (id,version);
            }
            async Task<HttpResponseMessage> Submit(HttpClient client,(long Id,string Version) draft,string key)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,Path(org,$"lab-requests/{draft.Id}/submit")) {Content=JsonContent.Create(new SubmitLabRequestBody(draft.Version))};
                request.Headers.Add("Idempotency-Key",key);
                return await client.SendAsync(request,token);
            }
            async Task<LabRequestSubmissionDto> Receipt(HttpClient client,(long Id,string Version) draft,string key)
            {
                using var response=await Submit(client,draft,key);
                response.StatusCode.Should().Be(HttpStatusCode.OK,await response.Content.ReadAsStringAsync(token));
                return (await response.Content.ReadFromJsonAsync<LabRequestSubmissionDto>(token))!;
            }
            var first=await Draft(aId); var second=await Draft(bId); var third=await Draft(aId);
            await Status(Submit(a,first,"first-series"),HttpStatusCode.Conflict,"LAB_REQUEST_SERIES_UNAVAILABLE");
            var seriesPath=Path(org,$"document-series/{year}");
            var initial=(await a.GetFromJsonAsync<DocumentSeriesDto>(seriesPath,token))!;
            initial.Prefix.Should().BeNull(); initial.Version.Should().Be("0000000000000000");
            await Status(b.GetAsync(seriesPath,token),HttpStatusCode.Forbidden);
            await Status(a.PutAsJsonAsync(seriesPath,new SetDocumentSeriesRequest("bad",initial.Version),token),HttpStatusCode.BadRequest,"DOCUMENT_SERIES_INVALID");
            // Direct SQL contracts cannot rely on collation-sensitive LIKE to reject NUL/non-ASCII.
            foreach (var invalidPrefix in new[] { "A\0B", "Aé", "A B", "AB " })
            {
                var status=await db.QuerySingleAsync<int>(new CommandDefinition("dbo.sp_Organization_DocumentSeries",
                    new { OrganizationId=org, ActorUserId=aId, FiscalYearId=year, Write=true, Prefix=invalidPrefix, ExpectedVersion=new byte[8] },
                    commandType:System.Data.CommandType.StoredProcedure,cancellationToken:token));
                status.Should().Be(4);
            }
            using(var configured=await a.PutAsJsonAsync(seriesPath,new SetDocumentSeriesRequest("LAB",initial.Version),token))
                configured.StatusCode.Should().Be(HttpStatusCode.OK);
            var receipts=await Task.WhenAll(Receipt(a,first,"first-series"),Receipt(b,second,"second-series"));
            receipts.Select(x=>x.DocumentNumber).Should().BeEquivalentTo(["LAB-000001","LAB-000002"]);
            (await Receipt(a,first,"first-series")).Should().Be(receipts[0]);
            var details=(await a.GetFromJsonAsync<LabRequestDto>(Path(org,$"lab-requests/{first.Id}"),token))!;
            details.DocumentNumber.Should().Be(receipts[0].DocumentNumber);
            var issued=(await a.GetFromJsonAsync<DocumentSeriesDto>(seriesPath,token))!;
            issued.LastIssued.Should().Be(2);
            await Status(a.PutAsJsonAsync(seriesPath,new SetDocumentSeriesRequest("RESET",issued.Version),token),HttpStatusCode.Conflict,"DOCUMENT_SERIES_CONFLICT");
            // Fault after counter increment, inside the same transaction. No partial number or state.
            await db.ExecuteAsync(new CommandDefinition($"""
                CREATE TRIGGER dbo.[{trigger}] ON dbo.LabRequestNumbers AFTER INSERT AS
                BEGIN
                 IF EXISTS(SELECT 1 FROM inserted WHERE OrganizationId={org} AND RequestId={third.Id})
                  THROW 51000,'Disposable number rollback probe',1;
                END;
                """,cancellationToken:token));
            await Status(Submit(a,third,"third-series"),HttpStatusCode.InternalServerError);
            (await a.GetFromJsonAsync<DocumentSeriesDto>(seriesPath,token))!.LastIssued.Should().Be(2);
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER dbo.[{trigger}];",cancellationToken:token));
            (await Receipt(a,third,"third-series")).DocumentNumber.Should().Be("LAB-000003");
            var exhausted=await Draft(aId);
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationDocumentSeries SET LastIssued=999999 WHERE OrganizationId=@org AND FiscalYearId=@year",new{org,year},cancellationToken:token));
            await Status(Submit(a,exhausted,"exhausted-series"),HttpStatusCode.Conflict,"LAB_REQUEST_SERIES_UNAVAILABLE");
            await db.ExecuteAsync(new CommandDefinition("UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=1 WHERE OrganizationId=@org AND PeriodId=@period",new{org,period},cancellationToken:token));
            (await Receipt(a,first,"first-series")).Should().Be(receipts[0]);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@org AND BranchId=@branch AND UserId=@aId",new{org,branch,aId},cancellationToken:token));
            await Status(Submit(a,first,"first-series"),HttpStatusCode.Forbidden);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.LabRequestNumbers WHERE OrganizationId=@org",new{org},cancellationToken:token))).Should().Be(3);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition($"DROP TRIGGER IF EXISTS dbo.[{trigger}]",cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
                DELETE dbo.LabRequestNumbers WHERE OrganizationId=@org;
                DELETE dbo.OrganizationDocumentSeries WHERE OrganizationId=@org;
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
        }
    }

    private static string Path(long org, string resource) => $"/api/organizations/{org}/{resource}";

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
            new RegisterRequest(email, Guid.NewGuid().ToString("N") + "Aa1!", "WORK", "Fixture"), token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(token))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth.User.Id;
    }

    private static Task<long> CreateOrg(SqlConnection db, CancellationToken token) =>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT INSERTED.Id VALUES(@name,1)",
            new { name = $"WORK-{Guid.NewGuid():N}" }, cancellationToken: token));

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
