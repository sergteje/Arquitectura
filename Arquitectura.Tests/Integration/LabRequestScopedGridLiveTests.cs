using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text;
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
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Extensions;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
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
            builder.UseSetting("LabRequests:Outbox:Enabled","false");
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
                INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@first,@firstId,1,N'line'),(@first,@secondId,1,N'line');
                """,new{first,firstId,secondId,actorA,actorB},cancellationToken:token));
            var otherId=await db.QuerySingleAsync<long>(new CommandDefinition("""
                INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                OUTPUT inserted.RequestId VALUES(@second,N'Other company',N'other-private-secret','draft',@actorB,@actorB,SYSUTCDATETIME(),SYSUTCDATETIME());
                """,new{second,actorB},cancellationToken:token));
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(@second,@otherId,1,N'line')",new{second,otherId},cancellationToken:token));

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

            // Broad sharing is limited to the exact access class and organization.
            var broadShared=await Read<DataTableViewDto>(a.PostAsJsonAsync(Grid(first,"views"),
                new SaveDataTableViewRequestDto{Name="Shared broad notes",Configuration=new(){Search="neutral"},IsShared=true},token),
                HttpStatusCode.Created,token);
            await Status(b.GetAsync(Grid(first,$"views/{broadShared.Id}"),token),HttpStatusCode.NotFound);
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@first,@own,@read),(@first,@own,@notes)",
                new{first,own,read=ReadRequests,notes=ReadRequestNotes},cancellationToken:token));
            var shared=await Read<DataTableViewDto>(b.GetAsync(Grid(first,$"views/{broadShared.Id}"),token),HttpStatusCode.OK,token);
            shared.IsOwner.Should().BeFalse();shared.IsShared.Should().BeTrue();
            await Status(b.GetAsync(Grid(second,$"views/{broadShared.Id}"),token),HttpStatusCode.NotFound);
            await Status(b.DeleteAsync(Grid(first,$"views/{broadShared.Id}"),token),HttpStatusCode.NotFound);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@own AND PermissionCode IN (@read,@notes)",
                new{first,own,read=ReadRequests,notes=ReadRequestNotes},cancellationToken:token));

            // A real XLSX generated by the normal writer preserves the exact IDs and authorized Notes.
            var xlsx=await Read<DataTableExportResponseDto>(a.PostAsJsonAsync(Grid(first,"export"),
                new DataTableExportRequestDto{AllFiltered=true,Page=1,PageSize=20,Sorting=[],Filters=JsonSerializer.SerializeToElement(Array.Empty<object>()),Format="xlsx"},token),
                HttpStatusCode.Accepted,token);
            await RunJob(factory,xlsx.RequestId,actorA,token);
            var xlsxStatus=await Read<DataTableExportStatusDto>(a.GetAsync(Export(first,xlsx.RequestId),token),HttpStatusCode.OK,token);
            xlsxStatus.Status.Should().Be("Completed");
            var xlsxBytes=await a.GetByteArrayAsync(Export(first,xlsx.RequestId)+"/download",token);
            using(var archive=new System.IO.Compression.ZipArchive(new MemoryStream(xlsxBytes)))
            {
                var xml=new StringBuilder();
                foreach(var entry in archive.Entries.Where(x=>x.FullName.EndsWith(".xml",StringComparison.Ordinal)))
                {
                    using var reader=new StreamReader(entry.Open());
                    xml.Append(await reader.ReadToEndAsync(token));
                }
                xml.ToString().Should().Contain(firstId.ToString()).And.Contain(secondId.ToString())
                    .And.Contain("alpha-private-secret").And.Contain("beta-private-secret").And.NotContain("other-private-secret");
            }
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@full AND PermissionCode=@code",
                new{first,full,code=ReadRequestNotes},cancellationToken:token));
            await Status(a.GetAsync(Export(first,xlsx.RequestId)+"/download",token),HttpStatusCode.Forbidden);
            (await Data(a,first,new(),token)).GetProperty("items")[0].TryGetProperty("Notes",out _).Should().BeFalse();

            // Validate column permission independently, and invalidate old settings access classes.
            await db.ExecuteAsync(new CommandDefinition("INSERT dbo.OrganizationRolePermissions VALUES(@first,@own,@code)",new{first,own,code=ReadRequestNotes},cancellationToken:token));
            var notes=await Data(b,first,new(),token);
            notes.GetProperty("items")[0].GetProperty("Notes").GetString().Should().Be("beta-private-secret");
            (await Read<DataTablePreferencesResponseDto>(b.GetAsync(Grid(first,"preferences"),token),HttpStatusCode.OK,token)).Revision.Should().Be(0);
            await Status(b.GetAsync(Grid(first,$"views/{savedView.Id}"),token),HttpStatusCode.NotFound);
            var queuedNotes=await Read<DataTableExportResponseDto>(b.PostAsJsonAsync(Grid(first,"export"),new DataTableExportRequestDto
                {AllFiltered=true,Page=1,PageSize=20,Sorting=[],Filters=JsonSerializer.SerializeToElement(Array.Empty<object>()),Format="xlsx"},token),HttpStatusCode.Accepted,token);
            await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@own AND PermissionCode=@code",new{first,own,code=ReadRequestNotes},cancellationToken:token));
            await RunJob(factory,queuedNotes.RequestId,actorB,token);
            (await db.QuerySingleAsync<string>(new CommandDefinition("SELECT Status FROM dbo.ExportRequests WHERE RequestId=@id",new{id=queuedNotes.RequestId},cancellationToken:token))).Should().Be("Failed");
            await Status(b.GetAsync(Export(first,queuedNotes.RequestId)+"/download",token),HttpStatusCode.Forbidden);
            // Deterministic revocation after the production writer publishes the immutable file, but
            // before the worker calls atomic SQL completion. The typed outcome must discard it.
            var late=await Read<DataTableExportResponseDto>(b.PostAsJsonAsync(Grid(first,"export"),
                new DataTableExportRequestDto{AllFiltered=true,Page=1,PageSize=20,Sorting=[],Filters=JsonSerializer.SerializeToElement(Array.Empty<object>())},token),
                HttpStatusCode.Accepted,token);
            var expectedName=$"LabRequests-{late.RequestId:N}.csv";
            var publishedBeforeRevocation=false;
            await RunJob(factory,late.RequestId,actorB,token,async path=>
            {
                publishedBeforeRevocation=File.Exists(path);
                await db.ExecuteAsync(new CommandDefinition("DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@first AND RoleId=@own AND PermissionCode=@code",
                    new{first,own,code=ReadOwnRequests},cancellationToken:token));
            });
            publishedBeforeRevocation.Should().BeTrue();
            var terminal=await db.QuerySingleAsync(new CommandDefinition("SELECT Status,FileName,FilePath,ExpiresAt FROM dbo.ExportRequests WHERE RequestId=@id",
                new{id=late.RequestId},cancellationToken:token));
            ((string)terminal.Status).Should().Be("Failed");
            ((string?)terminal.FileName).Should().BeNull();((string?)terminal.FilePath).Should().BeNull();((DateTime?)terminal.ExpiresAt).Should().BeNull();
            File.Exists(Path.Combine(storage,"scoped",expectedName)).Should().BeFalse("the exact definitively failed lease should not leave a published file");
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
                    DELETE dbo.OrganizationNotifications WHERE OrganizationId=@org;
                    DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=@org;
                    DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=@org;
                    DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=@org;
                    DELETE dbo.LabRequestAudit WHERE OrganizationId=@org;
                    DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=@org;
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

    private static async Task RunJob(WebApplicationFactory<global::Program> factory,Guid id,int actor,CancellationToken token,
        Func<string,Task>? afterPublish=null)
    {
        await using var scope=factory.Services.CreateAsyncScope();
        var services=scope.ServiceProvider;
        if(afterPublish is null)
            await services.GetRequiredService<DataTableExportJob>().ExecuteAsync(id,actor,token);
        else
        {
            var storage=new InterceptingStorage(services.GetRequiredService<IExportFileStorage>(),afterPublish);
            var job=new DataTableExportJob(services.GetRequiredService<IDataTableRepository>(),
                services.GetRequiredService<IGridDataProviderRegistry>(),storage,services.GetRequiredService<ILogger<DataTableExportJob>>(),
                services.GetRequiredService<ILabRequestGridRepository>(),services.GetRequiredService<ILabRequestGridProvider>());
            await job.ExecuteAsync(id,actor,token);
        }
    }

    private sealed class InterceptingStorage(IExportFileStorage inner,Func<string,Task> afterPublish):IExportFileStorage
    {
        public string? FindPublished(string fileName)=>inner.FindPublished(fileName);
        public async Task<Result<IExportFileWriter>> OpenWriteAsync(string fileName,CancellationToken token=default)
        {
            var result=await inner.OpenWriteAsync(fileName,token);
            return result.Map(writer=>(IExportFileWriter)new InterceptingWriter(writer,afterPublish));
        }
        public Task<Result<DataTableExportDownload>> OpenReadAsync(string? path,string? fileName,CancellationToken token=default)=>inner.OpenReadAsync(path,fileName,token);
        public Task<Result<DataTableExportDownload>> OpenScopedReadAsync(string name,CancellationToken token=default)=>inner.OpenScopedReadAsync(name,token);
        public Task<Result> DiscardScopedPublishedAsync(string name,CancellationToken token=default)=>inner.DiscardScopedPublishedAsync(name,token);
    }

    private sealed class InterceptingWriter(IExportFileWriter inner,Func<string,Task> afterPublish):IExportFileWriter
    {
        public Stream Content=>inner.Content;
        public async Task<Result<string>> CompleteAsync(CancellationToken token=default)
        {
            var result=await inner.CompleteAsync(token);
            if(result.TryGetValue(out var path)&&path is not null)await afterPublish(path);
            return result;
        }
        public ValueTask DisposeAsync()=>inner.DisposeAsync();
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
