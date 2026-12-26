using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Auth.Contracts;
using Modules.DataTable.Contracts;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Jobs;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

public sealed class LabRequestScopedGridLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION")=="1";

    [Fact(Skip="Requires disposable SQL and Redis.",SkipUnless=nameof(Enabled))]
    [Trait("Category","AuthLive")]
    public async Task RowsColumnsSettingsAndDurableExportsAreScopedAndReauthorize()
    {
        var token=TestContext.Current.CancellationToken;
        var storage=Path.Combine(Path.GetTempPath(),"lab-grid-"+Guid.NewGuid().ToString("N"));
        using var root=new WebApplicationFactory<global::Program>();
        var queue=new CapturingQueue();
        using var factory=root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:export:PermitLimit","1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit","1000");
            builder.UseSetting("DataTable:Export:OutputDirectory",storage);
            // Capture durable enqueue while running the production job entry point explicitly so revocation timing is deterministic.
            builder.ConfigureServices(services => { services.RemoveAll<IExportJobQueue>(); services.AddSingleton<IExportJobQueue>(queue); });
        });
        using var a=factory.CreateClient();
        using var b=factory.CreateClient();
        using var outsider=factory.CreateClient();
        var actorA=await Register(a,token);
        var actorB=await Register(b,token);
        _=await Register(outsider,token);
        await using var db=new SqlConnection(Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection"));
        await db.OpenAsync(token);
        long first=0,second=0;
        try
        {
            first=await CreateOrg(db,token);second=await CreateOrg(db,token);
            var full=await SeedRole(db,first,"Full",[ReadRequests,ReadRequestNotes,WriteRequests],token);
            var own=await SeedRole(db,first,"Own",[ReadOwnRequests],token);
            var broad=await SeedRole(db,second,"All no notes",[ReadRequests,WriteRequests],token);
            await SeedMember(db,first,actorA,full,token);
            await SeedMember(db,first,actorB,own,token);
            await SeedMember(db,second,actorB,broad,token);
            // Explicit high identities in disposable CI exercise the real SQL/JSON path (no conversion to JS numbers).
            var firstId=9007199254740992L;
            var secondId=9007199254740993L;
            await db.ExecuteAsync(new CommandDefinition("""
                SET IDENTITY_INSERT dbo.LabRequests ON;
                INSERT dbo.LabRequests(OrganizationId,RequestId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                VALUES(@first,@firstId,N'Alpha neutral',N'alpha-private-secret','draft',@actorA,@actorA,SYSUTCDATETIME(),SYSUTCDATETIME()),
                      (@first,@secondId,N'Beta neutral',N'beta-private-secret','draft',@actorB,@actorB,SYSUTCDATETIME(),SYSUTCDATETIME());
                SET IDENTITY_INSERT dbo.LabRequests OFF;
                INSERT dbo.LabRequestLines VALUES(@first,@firstId,1,N'line'),(@first,@secondId,1,N'line');
                """,new{first,firstId,secondId,actorA,actorB},cancellationToken:token));
            var otherId=await db.QuerySingleAsync<long>(new CommandDefinition("""
                INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                OUTPUT inserted.RequestId VALUES(@second,N'Other company',N'other-private-secret','draft',@actorB,@actorB,SYSUTCDATETIME(),SYSUTCDATETIME());
                """,new{second,actorB},cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.LabRequestLines VALUES(@second,@otherId,1,N'line')",new{second,otherId},cancellationToken:token));

            await Status(outsider.GetAsync(Grid(first,"definition"),token),HttpStatusCode.NotFound);
            await Status(a.GetAsync(Grid(second,"definition"),token),HttpStatusCode.NotFound);
            await Status(a.GetAsync("/api/datatable/LabRequests/definition",token),HttpStatusCode.NotFound);
            await Status(a.GetAsync("/api/datatable/WeatherForecasts/definition",token),HttpStatusCode.OK);
            var fullDefinition=await Read<DataTableDefinitionDto>(a.GetAsync(Grid(first,"definition"),token),HttpStatusCode.OK,token);
            var ownDefinition=await Read<DataTableDefinitionDto>(b.GetAsync(Grid(first,"definition"),token),HttpStatusCode.OK,token);
            fullDefinition.Columns.Should().Contain(c=>c.Key=="Notes");
            ownDefinition.Columns.Should().NotContain(c=>c.Key=="Notes");
            ownDefinition.Columns.Single(c=>c.Key=="Id").Metadata!.Value.GetProperty("selectedExportIdentity").GetString().Should().Be("int64String");
            var all=await Data(a,first,new(),token);
            all.GetProperty("items").EnumerateArray().Select(c=>c.GetProperty("Id").GetString()).Should().BeEquivalentTo([firstId.ToString(),secondId.ToString()]);
            var mine=await Data(b,first,new(),token);
            mine.GetProperty("totalCount").GetInt32().Should().Be(1);
            mine.GetProperty("items")[0].GetProperty("Id").GetString().Should().Be(secondId.ToString());
            mine.GetProperty("items")[0].TryGetProperty("Notes",out _).Should().BeFalse();
            var other=await Data(b,second,new(),token);
            other.GetProperty("items")[0].GetProperty("Id").GetString().Should().Be(otherId.ToString());
            other.GetProperty("items")[0].TryGetProperty("Notes",out _).Should().BeFalse();
            (await Data(b,first,new(){Search="beta-private-secret"},token)).GetProperty("totalCount").GetInt32().Should().Be(0);
            (await Data(a,first,new(){Search="alpha-private-secret"},token)).GetProperty("totalCount").GetInt32().Should().Be(1);
            foreach(var bad in new DataTableQueryRequestDto[]
            {
                new(){Sorting=[new(){Id="Notes"}]},new(){GroupBy=["Notes"]},
                new(){Filters=[new(){Id="Notes",Operator="contains",Value=JsonSerializer.SerializeToElement("secret")}]},
                new(){GroupPath=[new(){Id="Notes",Value=JsonSerializer.SerializeToElement("beta-private-secret")}]},
            })
                await Status(b.PostAsJsonAsync(Grid(first,"data"),bad,token),HttpStatusCode.BadRequest);
            var grouped=await Data(b,first,new(){GroupBy=["State"]},token);
            grouped.GetProperty("items")[0].GetProperty("__count").GetInt32().Should().Be(1);
            var detail=await Data(b,first,new(){GroupPath=[new(){Id="State",Value=JsonSerializer.SerializeToElement("draft")}]},token);
            detail.GetProperty("totalCount").GetInt32().Should().Be(1);
            var ids=new[]{firstId.ToString(),secondId.ToString()};
            var selected=await Data(b,first,new(){Filters=[new(){Id="Id",Operator="in",Value=JsonSerializer.SerializeToElement(ids)}]},token);
            selected.GetProperty("totalCount").GetInt32().Should().Be(1);

            await Status(b.GetAsync($"/api/organizations/{first}/lab-requests/{firstId}",token),HttpStatusCode.NotFound);
            var allowedDetail=await Read<JsonElement>(b.GetAsync($"/api/organizations/{first}/lab-requests/{secondId}",token),HttpStatusCode.OK,token);
            allowedDetail.GetProperty("notes").ValueKind.Should().Be(JsonValueKind.Null);
            await Status(b.PostAsJsonAsync($"/api/organizations/{second}/lab-requests",new{subject="Cannot overwrite",notes="hidden",lines=new[]{"line"}},token),HttpStatusCode.Forbidden);

            var prefs=new SaveDataTablePreferencesRequestDto { Preferences=new(){Columns=[new(){Key="Subject",Order=1}]} };
            var savedPrefs=await Read<DataTablePreferencesResponseDto>(b.PutAsJsonAsync(Grid(first,"preferences"),prefs,token),HttpStatusCode.OK,token);
            savedPrefs.Revision.Should().Be(1);
            var secondPrefs=await Read<DataTablePreferencesResponseDto>(b.GetAsync(Grid(second,"preferences"),token),HttpStatusCode.OK,token);
            secondPrefs.Revision.Should().Be(0);
            await Status(b.PutAsJsonAsync(Grid(first,"preferences"),prefs,token),HttpStatusCode.Conflict);
            await Status(b.PutAsJsonAsync(Grid(first,"preferences"),new SaveDataTablePreferencesRequestDto{ExpectedRevision=1,Preferences=new(){Columns=[new(){Key="Notes",Order=1}]}},token),HttpStatusCode.BadRequest);
            var view=new SaveDataTableViewRequestDto{Name="Private",Configuration=new(){Search="neutral"}};
            var savedView=await Read<DataTableViewDto>(b.PostAsJsonAsync(Grid(first,"views"),view,token),HttpStatusCode.Created,token);
            await Status(b.GetAsync(Grid(second,$"views/{savedView.Id}"),token),HttpStatusCode.NotFound);
            await Status(a.GetAsync(Grid(first,$"views/{savedView.Id}"),token),HttpStatusCode.NotFound);
            await Status(b.PostAsJsonAsync(Grid(first,"views"),new SaveDataTableViewRequestDto{Name="No shared own",Configuration=new(),IsShared=true},token),HttpStatusCode.Forbidden);

            var export=new DataTableExportRequestDto{AllFiltered=true,Page=1,PageSize=20,Sorting=[],Filters=JsonSerializer.SerializeToElement(new[]{new{Id="Id",Operator="in",Value=ids}})};
            var queued=await Read<DataTableExportResponseDto>(b.PostAsJsonAsync(Grid(first,"export"),export,token),HttpStatusCode.Accepted,token);
            queue.Items.Should().Contain((queued.RequestId,actorB));
            await RunJob(factory,queued.RequestId,actorB,token);
            var status=await Read<DataTableExportStatusDto>(b.GetAsync(Export(first,queued.RequestId),token),HttpStatusCode.OK,token);
            status.Status.Should().Be("Completed");
            var csv=await b.GetStringAsync(Export(first,queued.RequestId)+"/download",token);
            csv.Should().Contain(secondId.ToString()).And.Contain("Beta neutral").And.NotContain(firstId.ToString()).And.NotContain("beta-private-secret");
            await Status(b.GetAsync(Export(second,queued.RequestId)+"/download",token),HttpStatusCode.NotFound);
            await Status(a.GetAsync(Export(first,queued.RequestId)+"/download",token),HttpStatusCode.NotFound);
            await Status(b.GetAsync($"/api/datatable/exports/{queued.RequestId}/download",token),HttpStatusCode.NotFound);

            // Validate column permission independently, and invalidate old settings access classes.
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@first,@own,@code)",new{first,own,code=ReadRequestNotes},cancellationToken:token));
            var notes=await Data(b,first,new(),token);
            notes.GetProperty("items")[0].GetProperty("Notes").GetString().Should().Be("beta-private-secret");
            (await Read<DataTablePreferencesResponseDto>(b.GetAsync(Grid(first,"preferences"),token),HttpStatusCode.OK,token)).Revision.Should().Be(0);
            await Status(b.GetAsync(Grid(first,$"views/{savedView.Id}"),token),HttpStatusCode.NotFound);
            var queuedNotes=await Read<DataTableExportResponseDto>(b.PostAsJsonAsync(Grid(first,"export"),new DataTableExportRequestDto
                {AllFiltered=true,Page=1,PageSize=20,Sorting=[],Format="xlsx"},token),HttpStatusCode.Accepted,token);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@own AND PermissionCode=@code",new{first,own,code=ReadRequestNotes},cancellationToken:token));
            await RunJob(factory,queuedNotes.RequestId,actorB,token);
            (await db.QuerySingleAsync<string>(new CommandDefinition("SELECT Status FROM dbo.ExportRequests WHERE RequestId=@id",new{id=queuedNotes.RequestId},cancellationToken:token))).Should().Be("Failed");
            await Status(b.GetAsync(Export(first,queuedNotes.RequestId)+"/download",token),HttpStatusCode.Forbidden);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@own AND PermissionCode=@code",new{first,own,code=ReadOwnRequests},cancellationToken:token));
            await Status(b.GetAsync(Export(first,queued.RequestId)+"/download",token),HttpStatusCode.Forbidden);
            await Status(b.GetAsync(Grid(first,"definition"),token),HttpStatusCode.Forbidden);
            await Status(b.GetAsync(Grid(second,"definition"),token),HttpStatusCode.OK);
        }
        finally
        {
            foreach(var org in new[]{first,second}.Where(x=>x>0))
                await db.ExecuteAsync(new CommandDefinition("""
                    DELETE dbo.ExportRequests WHERE OrganizationId=@org;
                    DELETE dbo.UserTableViews WHERE OrganizationId=@org;
                    DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId=@org;
                    DELETE dbo.UserTablePreferences WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestLines WHERE OrganizationId=@org;
                    DELETE dbo.LabRequests WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationRoles WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationMemberships WHERE OrganizationId=@org;
                    DELETE dbo.Organizations WHERE Id=@org;
                    """,new{org},cancellationToken:token));
            if(Directory.Exists(storage))Directory.Delete(storage,true);
        }
    }

    private static async Task RunJob(WebApplicationFactory<global::Program> factory,Guid id,int actor,CancellationToken token)
    {
        await using var scope=factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DataTableExportJob>().ExecuteAsync(id,actor,token);
    }

    private sealed class CapturingQueue : IExportJobQueue
    {
        public System.Collections.Concurrent.ConcurrentQueue<(Guid,int)> Items {get;}=new();
        public void Enqueue(Guid requestId,int userId)=>Items.Enqueue((requestId,userId));
    }
    private static string Grid(long org,string resource)=>$"/api/organizations/{org}/datatable/LabRequests/{resource}";
    private static string Export(long org,Guid id)=>$"/api/organizations/{org}/datatable/exports/{id}";
    private static Task<JsonElement> Data(HttpClient client,long org,DataTableQueryRequestDto request,CancellationToken token) =>
        Read<JsonElement>(client.PostAsJsonAsync(Grid(org,"data"),request,token),HttpStatusCode.OK,token);
    private static async Task<T> Read<T>(Task<HttpResponseMessage> task,HttpStatusCode expected,CancellationToken token)
    {
        using var response=await task;
        var body=await response.Content.ReadAsStringAsync(token);
        response.StatusCode.Should().Be(expected,body);
        return JsonSerializer.Deserialize<T>(body,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
    private static async Task Status(Task<HttpResponseMessage> task,HttpStatusCode expected)
    {
        using var response=await task;
        response.StatusCode.Should().Be(expected,await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
    private static async Task<int> Register(HttpClient client,CancellationToken token)
    {
        var auth=await Read<AuthResponse>(client.PostAsJsonAsync("/api/auth/register",new RegisterRequest(
            $"lab-grid-{Guid.NewGuid():N}@example.invalid",Guid.NewGuid().ToString("N")+"Aa1!","Grid","Fixture"),token),HttpStatusCode.Created,token);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",auth.AccessToken);
        return auth.User.Id;
    }
    private static Task<long> CreateOrg(SqlConnection db,CancellationToken token) =>
        db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.Organizations(Name,IsActive) OUTPUT inserted.Id VALUES(@name,1)",new{name=$"GRID-{Guid.NewGuid():N}"},cancellationToken:token));
    private static async Task<long> SeedRole(SqlConnection db,long org,string name,string[] codes,CancellationToken token)
    {
        var role=await db.QuerySingleAsync<long>(new CommandDefinition("INSERT dbo.OrganizationRoles(OrganizationId,Name) OUTPUT inserted.RoleId VALUES(@org,@name)",new{org,name},cancellationToken:token));
        foreach(var code in codes)await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@org,@role,@code)",new{org,role,code},cancellationToken:token));
        return role;
    }
    private static Task<int> SeedMember(SqlConnection db,long org,int user,long role,CancellationToken token)=>
        db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationMemberships VALUES(@org,@user,1); INSERT dbo.OrganizationMembershipRoles VALUES(@org,@user,@role)",new{org,user,role},cancellationToken:token));
}
