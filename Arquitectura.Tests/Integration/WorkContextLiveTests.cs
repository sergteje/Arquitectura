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
            await Mutate(new("close",FiscalYearId:year,PeriodId:period));
            var current=await db.QuerySingleAsync<byte[]>(new CommandDefinition("SELECT Version FROM dbo.LabRequests WHERE OrganizationId=@org AND RequestId=@id",new{org=first,id=requestId},cancellationToken:token));
            var status=await db.QuerySingleAsync<int>(new CommandDefinition("""
                DECLARE @Result TABLE(Status INT,Payload NVARCHAR(MAX));
                BEGIN TRANSACTION;
                INSERT @Result EXEC dbo.sp_LabRequest_Submit @OrganizationId=@org,@ActorUserId=@user,@RequestId=@id,@IdempotencyKey='context-test',@ExpectedVersion=@ver;
                ROLLBACK TRANSACTION;
                SELECT Status FROM @Result;
                """,new{org=first,user=aId,id=requestId,ver=current},cancellationToken:token));
            status.Should().Be(6);
            (await db.QuerySingleAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM dbo.OrganizationWorkContextAudit WHERE OrganizationId=@org AND Action IN ('close','reopen')",new{org=first},cancellationToken:token))).Should().Be(3);
        }
        finally
        {
            await db.ExecuteAsync(new CommandDefinition("""
                DELETE dbo.OrganizationWorkContextAudit WHERE OrganizationId IN (@first,@second);
                DELETE dbo.LabRequestWorkContexts WHERE OrganizationId IN (@first,@second);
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
