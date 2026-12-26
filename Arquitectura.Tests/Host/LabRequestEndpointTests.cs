using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class LabRequestEndpointTests
{
    [Fact]
    public async Task HttpContractUsesActorRouteIdentityBoundedContentAndVersion()
    {
        const long org=9007199254740993L, id=9007199254741011L;
        var token = TestContext.Current.CancellationToken;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = DateTimeOffset.UtcNow;
        var value = new LabRequestDto(org.ToString(),id.ToString(),"Fixture",null,"draft","AABBCCDDEEFF0011",now,now,[new(1,"Line")]);
        var page = new LabRequestPage([new(org.ToString(),id.ToString(),"Fixture","draft",value.Version,now,now)],1,1,20);
        var repository = new Mock<ILabRequestRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(42,org,1,20,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestPage>.Success(page));
        repository.Setup(x => x.GetAsync(42,org,id,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestDto>.Success(value));
        repository.Setup(x => x.GetAsync(42,org,99,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestDto>.Failure(LabRequestErrors.NotFound()));
        repository.Setup(x => x.SaveAsync(42,org,null,null,It.Is<SaveLabRequestBody>(b => b.Subject=="Fixture" && b.Version==null),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestDto>.Success(value));
        repository.Setup(x => x.SaveAsync(42,org,id,It.Is<byte[]>(b=>b.SequenceEqual(Convert.FromHexString(value.Version))),
            It.Is<SaveLabRequestBody>(b=>b.Subject=="Fixture"),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestDto>.Failure(LabRequestErrors.Conflict()));

        var traceRepository=new Mock<ILabRequestTraceRepository>(MockBehavior.Strict);
        var trace=new LabRequestTraceDto(value.Version,true,true,[],[],[]);
        traceRepository.Setup(x=>x.ExecuteAsync(42,org,id,"read",null,null,null,null,null,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestTraceDto>.Success(trace));
        traceRepository.Setup(x=>x.ExecuteAsync(42,org,id,"link",id+1,"related",It.IsAny<byte[]>(),It.IsAny<byte[]>(),null,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestTraceDto>.Success(trace));
        var docId=Guid.NewGuid();
        traceRepository.Setup(x=>x.ExecuteAsync(42,org,id,"attach",null,null,It.IsAny<byte[]>(),null,docId,It.IsAny<CancellationToken>())).ReturnsAsync(Result<LabRequestTraceDto>.Success(trace));
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", key);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("Documents:Enabled","true");
            builder.ConfigureTestServices(services => { services.AddSingleton(repository.Object); services.AddSingleton(traceRepository.Object); });
        });
        using var client = factory.CreateClient();
        var route = $"/api/organizations/{org}/lab-requests";
        using(var unauthenticated=await client.GetAsync(route,token))
        {
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            unauthenticated.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        using(var list=await client.GetAsync(route+"?userId=99&organizationId=100",token))
        {
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            list.Headers.CacheControl!.NoStore.Should().BeTrue();
            var data=await list.Content.ReadFromJsonAsync<LabRequestPage>(token);
            data!.Items.Single().RequestId.Should().Be(id.ToString());
        }
        using(var detail=await client.GetAsync(route+"/"+id,token))
        {
            detail.StatusCode.Should().Be(HttpStatusCode.OK);
            (await detail.Content.ReadFromJsonAsync<LabRequestDto>(token))!.Version.Should().Be(value.Version);
        }
        using(var absent=await client.GetAsync(route+"/99",token))
            absent.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using(var created=await client.PostAsJsonAsync(route,new { subject="Fixture", lines=new[]{"Line"}, organizationId="99", actorUserId=99 },token))
        {
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            created.Headers.Location!.ToString().Should().Be(route+"/"+id);
            (await created.Content.ReadFromJsonAsync<LabRequestDto>(token))!.OrganizationId.Should().Be(org.ToString());
        }
        using(var conflict=await client.PutAsJsonAsync(route+"/"+id,new SaveLabRequestBody("Fixture",null,["Line"],value.Version),token))
        {
            conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            conflict.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await conflict.Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_CONFLICT");
        }
        using(var invalid=await client.PostAsJsonAsync(route,new SaveLabRequestBody(" ",null,[]),token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var invalid=await client.PutAsJsonAsync(route+"/"+id,new SaveLabRequestBody("Fixture",null,["Line"],"bad"),token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var invalid=await client.GetAsync(route+"?pageSize=101",token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var result=await client.GetAsync($"{route}/{id}/trace",token))
            result.StatusCode.Should().Be(HttpStatusCode.OK);
        using(var result=await client.PostAsJsonAsync($"{route}/{id}/links/{id+1}",new LinkLabRequestBody("related",value.Version,value.Version),token))
            result.StatusCode.Should().Be(HttpStatusCode.OK);
        using(var result=await client.PostAsJsonAsync($"{route}/{id}/attachments/{docId}",new AttachLabRequestBody(value.Version),token))
            result.StatusCode.Should().Be(HttpStatusCode.OK);
        traceRepository.VerifyAll();
        repository.VerifyAll();
    }

    private static string CreateToken(string key)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"42\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }
}
