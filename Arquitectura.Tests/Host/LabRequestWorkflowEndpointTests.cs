using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class LabRequestWorkflowEndpointTests
{
    [Fact]
    public async Task BrowserAndConcreteDispatchUseScopedHistoryAndNeutralWorkflowResults()
    {
        const long org=9007199254740993L,id=9007199254741011L,own=id+1;
        const string version="AABBCCDDEEFF0011";
        var token=TestContext.Current.CancellationToken;
        var signingKey=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var page=new LabRequestHistoryPage([new("submitted","draft","submitted",DateTimeOffset.UtcNow)],1,1,20);
        var receipt=new LabRequestTransitionDto(org.ToString(),id.ToString(),"approved","1122334455667788",DateTimeOffset.UtcNow);
        var requests=new Mock<ILabRequestRepository>(MockBehavior.Strict);
        var auditPage=new LabRequestAuditPage([new("9007199254740993",id.ToString(),42,"updated","draft","draft",1,2,DateTimeOffset.UtcNow)],1,1,20);
        var auditQuery=new ListLabRequestAuditQuery(org,id,42,"updated",1,20);
        requests.Setup(x=>x.ListAuditAsync(42,auditQuery,It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestAuditPage>.Success(auditPage));
        requests.Setup(x=>x.GetHistoryAsync(42,org,id,1,20,It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestHistoryPage>.Success(page));
        requests.Setup(x=>x.GetHistoryAsync(42,org,99,1,20,It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestHistoryPage>.Failure(LabRequestErrors.NotFound()));
        var transitions=new Mock<ILabRequestTransitionRepository>(MockBehavior.Strict);
        transitions.Setup(x=>x.LoadAsync(42,org,id,"approve",It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(new(org,id,21,22,"submitted",version)));
        transitions.Setup(x=>x.LoadAsync(42,org,own,"approve",It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestTransitionSnapshot>.Success(new(org,own,42,22,"submitted",version)));
        transitions.Setup(x=>x.TransitionAsync(42,org,id,It.IsAny<LabRequestTransitionPlan>(),"Key",It.IsAny<byte[]>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestTransitionDto>.Success(receipt));
        transitions.Setup(x=>x.TransitionAsync(42,org,id,It.IsAny<LabRequestTransitionPlan>(),"Stale",It.IsAny<byte[]>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestTransitionDto>.Failure(LabRequestErrors.Conflict()));

        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",signingKey);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>{services.AddSingleton(requests.Object);services.AddSingleton(transitions.Object);});
        });
        using var client=factory.CreateClient();
        var route=$"/api/organizations/{org}/lab-requests";
        using(var absent=await client.GetAsync($"{route}/{id}/history",token))
            absent.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using(var absent=await Send(client,$"{route}/{id}/transitions/approve","Key",version,token))
            absent.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",Token(signingKey));
        using(var audit=await client.GetAsync($"{route}/audit?requestId={id}&actorUserId=42&action=updated",token))
        {
            audit.StatusCode.Should().Be(HttpStatusCode.OK);
            audit.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await audit.Content.ReadFromJsonAsync<LabRequestAuditPage>(token)).Should().BeEquivalentTo(auditPage);
        }
        foreach(var invalid in new[]{"?page=0","?pageSize=51","?requestId=0","?actorUserId=0","?action=unknown"})
            using(var rejected=await client.GetAsync($"{route}/audit{invalid}",token))
                rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var history=await client.GetAsync($"{route}/{id}/history",token))
        {
            history.StatusCode.Should().Be(HttpStatusCode.OK);
            history.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await history.Content.ReadFromJsonAsync<LabRequestHistoryPage>(token)).Should().BeEquivalentTo(page);
        }
        using(var excessive=await client.GetAsync($"{route}/{id}/history?pageSize=51",token))
            excessive.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var foreign=await client.GetAsync($"{route}/99/history",token))
            foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using(var approved=await Send(client,$"{route}/{id}/transitions/approve","Key",version,token))
        {
            approved.StatusCode.Should().Be(HttpStatusCode.OK);
            approved.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await approved.Content.ReadFromJsonAsync<LabRequestTransitionDto>(token)).Should().BeEquivalentTo(receipt);
        }
        using(var invalid=await Send(client,$"{route}/{id}/transitions/APPROVE","Key",version,token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var conflict=await Send(client,$"{route}/{id}/transitions/approve","Stale",version,token))
        {
            conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await conflict.Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_CONFLICT");
        }
        using(var forbidden=await Send(client,$"{route}/{own}/transitions/approve","Key",version,token))
        {
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await forbidden.Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_SEPARATION_REQUIRED");
        }

        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        using var direct=factory.WithWebHostBuilder(builder=>builder.ConfigureTestServices(services=>services.AddSingleton(current.Object)));
        using var scope=direct.Services.CreateScope();
        var mediator=scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        (await mediator.Send<GetLabRequestHistoryQuery,Result<LabRequestHistoryPage,RequestError>>(new(org,id,1,20),token))
            .ShouldSucceed().Should().BeSameAs(page);
        (await mediator.Send<GetLabRequestHistoryQuery,Result<LabRequestHistoryPage,RequestError>>(new(org,id,1,51),token))
            .ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<TransitionLabRequestCommand,Result<LabRequestTransitionDto,RequestError>>(
            new(org,id,"approve","Key",new(version)),token)).ShouldSucceed().Should().BeSameAs(receipt);
        (await mediator.Send<TransitionLabRequestCommand,Result<LabRequestTransitionDto,RequestError>>(
            new(org,id,"reject",null,new(version)),token)).ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        (await mediator.Send<ListLabRequestAuditQuery,Result<LabRequestAuditPage,RequestError>>(auditQuery,token))
            .ShouldSucceed().Should().BeSameAs(auditPage);
        requests.VerifyAll();
        transitions.VerifyAll();
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client,string route,string key,string version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,route){Content=JsonContent.Create(new TransitionLabRequestBody(version))};
        request.Headers.Add("Idempotency-Key",key);
        return await client.SendAsync(request,token);
    }

    private static string Token(string key)
    {
        static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
        var header=B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload=B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"42\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac=new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header+"."+payload)))}";
    }
}
