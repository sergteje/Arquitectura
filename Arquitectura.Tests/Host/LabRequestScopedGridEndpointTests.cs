using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Persistence;
using Modules.DataTable.Scoped;
using Modules.DataTable.Jobs;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class LabRequestScopedGridEndpointTests
{
    private const string SigningKey="lab-grid-endpoint-test-key-only-0123456789";
    private static readonly Guid ExportId=Guid.Parse("6df66d9c-9a0a-4a2d-baa5-554f868d8412");
    private const string Prefix="/api/organizations/101/datatable";
    private const string Table=Prefix+"/LabRequests";

    [Fact]
    public async Task EveryScopedRouteUsesSignedActorAndOrganizationThroughGeneratedMediator()
    {
        var token=TestContext.Current.CancellationToken;
        var store=new ScopedStore();
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("ASPNETCORE_ENVIRONMENT","Development");
            builder.UseSetting("Jwt:Key",SigningKey);
            builder.UseSetting("RateLimiting:read:PermitLimit","1000");
            builder.UseSetting("RateLimiting:write:PermitLimit","1000");
            builder.UseSetting("RateLimiting:export:PermitLimit","1000");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ILabRequestGridRepository>();services.AddSingleton<ILabRequestGridRepository>(store);
                services.RemoveAll<ILabRequestGridProvider>();services.AddSingleton<ILabRequestGridProvider>(store);
                services.RemoveAll<IExportJobQueue>();services.AddSingleton<IExportJobQueue>(store);
                services.RemoveAll<IExportFileStorage>();services.AddSingleton<IExportFileStorage>(store);
            });
        });
        using var client=factory.CreateClient();
        var routes=new (HttpMethod Method,string Path,object? Body,HttpStatusCode Status)[]
        {
            (HttpMethod.Get,Prefix+"/",null,HttpStatusCode.OK),
            (HttpMethod.Get,Table+"/definition",null,HttpStatusCode.OK),
            (HttpMethod.Post,Table+"/data",new{page=1,pageSize=20},HttpStatusCode.OK),
            (HttpMethod.Get,Table+"/preferences",null,HttpStatusCode.OK),
            (HttpMethod.Put,Table+"/preferences",new{schemaVersion=1,expectedRevision=0,preferences=new{columns=Array.Empty<object>(),sorting=Array.Empty<object>(),density="comfortable",pageSize=20}},HttpStatusCode.OK),
            (HttpMethod.Delete,Table+"/preferences",null,HttpStatusCode.NoContent),
            (HttpMethod.Get,Table+"/views",null,HttpStatusCode.OK),
            (HttpMethod.Get,Table+"/views/1",null,HttpStatusCode.OK),
            (HttpMethod.Post,Table+"/views",new{name="Fixture",configuration=new{schemaVersion=1}},HttpStatusCode.Created),
            (HttpMethod.Put,Table+"/views/1/default",null,HttpStatusCode.OK),
            (HttpMethod.Put,Table+"/views/1",new{name="Fixture",configuration=new{schemaVersion=1}},HttpStatusCode.OK),
            (HttpMethod.Delete,Table+"/views/1",null,HttpStatusCode.NoContent),
            (HttpMethod.Post,Table+"/export",new{format="csv",allFiltered=true,page=1,pageSize=20,sorting=Array.Empty<object>(),filters=Array.Empty<object>()},HttpStatusCode.Accepted),
            (HttpMethod.Get,Prefix+$"/exports/{ExportId}",null,HttpStatusCode.OK),
            (HttpMethod.Get,Prefix+$"/exports/{ExportId}/download",null,HttpStatusCode.OK),
        };
        foreach(var route in routes)
        {
            using var request=new HttpRequestMessage(route.Method,route.Path);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Jwt("12"));
            if(route.Body is not null)request.Content=JsonContent.Create(route.Body);
            using var response=await client.SendAsync(request,token);
            var body=await response.Content.ReadAsStringAsync(token);
            response.StatusCode.Should().Be(route.Status,body);
            if(route.Status==HttpStatusCode.Created)response.Headers.Location!.ToString().Should().StartWith(Table+"/views/");
            if(route.Path==Prefix+$"/exports/{ExportId}")body.Should().Contain(Prefix+"/exports/");
            if(route.Path.EndsWith("/download",StringComparison.Ordinal))body.Should().Be("safe");
        }
        store.EnqueueCalls.Should().Be(1);
        store.ScopedReads.Should().BeGreaterThan(10);
        // An authenticated JWT without a valid signed actor is never converted into a scope.
        foreach(var route in routes)
        {
            using var request=new HttpRequestMessage(route.Method,route.Path);
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Jwt("not-an-int"));
            if(route.Body is not null)request.Content=JsonContent.Create(route.Body);
            using var response=await client.SendAsync(request,token);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        // Scope/table separation even if both endpoints are reachable and signed.
        using var bad=new HttpRequestMessage(HttpMethod.Get,"/api/organizations/101/datatable/WeatherForecasts/definition");
        bad.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Jwt("12"));
        using var rejected=await client.SendAsync(bad,token);
        rejected.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var badCreate=new HttpRequestMessage(HttpMethod.Post,"/api/organizations/101/datatable/WeatherForecasts/views");
        badCreate.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Jwt("12"));
        badCreate.Content=JsonContent.Create(new{name="Fixture",configuration=new{schemaVersion=1}});
        using var rejectedCreate=await client.SendAsync(badCreate,token);
        rejectedCreate.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var badDownload=new HttpRequestMessage(HttpMethod.Get,Prefix+$"/exports/{Guid.NewGuid()}/download");
        badDownload.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Jwt("12"));
        using var rejectedDownload=await client.SendAsync(badDownload,token);
        rejectedDownload.StatusCode.Should().Be(HttpStatusCode.NotFound);

    }
    private static string Jwt(string actor)
    {
        static string B64(byte[] value)=>Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');
        var h=B64(Encoding.UTF8.GetBytes("""{"alg":"HS256","typ":"JWT"}"""));
        var p=B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"{actor}\",\"email\":\"fixture@example.invalid\",\"exp\":{DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds()},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac=new HMACSHA256(Encoding.UTF8.GetBytes(SigningKey));
        return $"{h}.{p}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(h+"."+p)))}";
    }

    private sealed class ScopedStore : ILabRequestGridRepository,ILabRequestGridProvider,IExportJobQueue,IExportFileStorage
    {
        private static readonly LabRequestGridAccess Scope=new(101,12,LabRequestGridAccessMask.AllRows);
        private static readonly DataTableDefinitionDto Definition=new("LabRequests","Requests",null,1,20,100,"comfortable",
            new(true,true,true,true,true,true,true),[new("Id","ID",null,"string",null,null,true,1,null,null,null,null,true,true,false,true,true,true,true,null,["equals","in"],null,null)]);
        public int EnqueueCalls {get;private set;}
        public int ScopedReads {get;private set;}
        public Task<Result<LabRequestGridDefinition>> GetDefinitionAsync(long organizationId,int actorUserId,LabRequestGridAccessMask? required,CancellationToken token)
        {
            organizationId.Should().Be(Scope.OrganizationId);actorUserId.Should().Be(Scope.ActorUserId);ScopedReads++;
            return Success(new LabRequestGridDefinition(Scope,Definition));
        }
        public Task<Result<PaginatedResponse<Dictionary<string,object>>>> ExecuteAsync(LabRequestGridAccess access,DataTableQueryRequestDto request,DataTableDefinitionDto definition,CancellationToken token)
        {
            access.Should().Be(Scope);
            return Success(PaginatedResponse<Dictionary<string,object>>.Create([new(){["Id"]="9007199254740993"}],1,20,1));
        }
        public Task<Result<DataTablePreferencesResponseDto>> PreferencesAsync(LabRequestGridAccess access,GridPreferenceOperation operation,SaveDataTablePreferencesRequestDto? request,CancellationToken token)
        {
            access.Should().Be(Scope);
            return Success(new DataTablePreferencesResponseDto{Revision=operation==GridPreferenceOperation.Save?1:0,Preferences=request?.Preferences});
        }
        public Task<Result<List<DataTableViewDto>>> ViewsAsync(LabRequestGridAccess access,GridViewOperation operation,int? id,SaveDataTableViewRequestDto? request,CancellationToken token)
        {
            access.Should().Be(Scope);
            return Success(operation==GridViewOperation.Delete?new List<DataTableViewDto>():[new(1,"LabRequests","Fixture",null,new(),false,false,true,null,null)]);
        }
        public Task<Result<DataTableExportResponseDto>> CreateExportAsync(LabRequestGridAccess access,ExportRequestPayload payload,CancellationToken token)
        {
            access.Should().Be(Scope);return Success(new DataTableExportResponseDto{RequestId=ExportId,Message="Export started"});
        }
        public Task<Result<ExportRequestRecord>> GetExportAsync(long organizationId,int actorUserId,Guid requestId,CancellationToken token)
        {
            organizationId.Should().Be(Scope.OrganizationId);actorUserId.Should().Be(Scope.ActorUserId);
            if(requestId!=ExportId)return Task.FromResult(Result<ExportRequestRecord>.Failure(global::Modules.DataTable.Errors.DataTableErrors.ExportNotFound()));
            return Success(new ExportRequestRecord(requestId,"LabRequests","Completed","[]",null,"[]",1,20,true,null,null,
                $"LabRequests-{ExportId:N}.csv","ignored-client-path",null,DateTime.UtcNow,DateTime.UtcNow,DateTime.UtcNow.AddHours(1),"csv",organizationId,2,actorUserId));
        }
        public Task<Result<ExportRequestRecord>> ResolveWorkerExportAsync(int actorUserId,Guid requestId,CancellationToken token) =>
            throw new InvalidOperationException("HTTP must not use the worker lookup.");
        public void Enqueue(Guid requestId,int userId){requestId.Should().Be(ExportId);userId.Should().Be(12);EnqueueCalls++;}
        public string? FindPublished(string fileName)=>throw new InvalidOperationException();
        public Task<Result<IExportFileWriter>> OpenWriteAsync(string fileName,CancellationToken token=default)=>throw new InvalidOperationException();
        public Task<Result<DataTableExportDownload>> OpenReadAsync(string? filePath,string? fileName,CancellationToken token=default)=>throw new InvalidOperationException("Scoped downloads must not trust stored file paths.");
        public Task<Result<DataTableExportDownload>> OpenScopedReadAsync(string expectedFileName,CancellationToken token=default)
        {
            expectedFileName.Should().Be($"LabRequests-{ExportId:N}.csv");
            return Success(new DataTableExportDownload(new MemoryStream("safe"u8.ToArray()),expectedFileName,"text/csv"));
        }
        private static Task<Result<T>> Success<T>(T value)=>Task.FromResult(Result<T>.Success(value));
    }
}
