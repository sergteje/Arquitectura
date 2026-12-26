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

public sealed class LabRequestSubmissionEndpointTests
{
    [Fact]
    public async Task BrowserAndConcreteGeneratedDispatchRequireBoundedKeyAndPreserveResult()
    {
        var token=TestContext.Current.CancellationToken;
        const long org=9007199254740993L,id=9007199254741011L;
        var signingKey=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var receipt=new LabRequestSubmissionDto(org.ToString(),id.ToString(),"submitted","1122334455667788",DateTimeOffset.UtcNow);
        var repository=new Mock<ILabRequestSubmissionRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.SubmitAsync(42,org,id,"Key",It.Is<byte[]>(bytes=>bytes.SequenceEqual(Convert.FromHexString("AABBCCDDEEFF0011"))),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestSubmissionDto>.Success(receipt));
        repository.Setup(x=>x.SubmitAsync(42,org,id,"Mismatch",It.IsAny<byte[]>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<LabRequestSubmissionDto>.Failure(LabRequestErrors.IdempotencyConflict()));

        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",signingKey);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>services.AddSingleton(repository.Object));
        });
        using var client=factory.CreateClient();
        var route=$"/api/organizations/{org}/lab-requests/{id}/submit";
        using(var unauthenticated=await client.PostAsJsonAsync(route,new SubmitLabRequestBody("AABBCCDDEEFF0011"),token))
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",CreateToken(signingKey));
        using(var missing=await client.PostAsJsonAsync(route,new SubmitLabRequestBody("AABBCCDDEEFF0011"),token))
            missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using(var success=await Send(client,route,"Key","aabbccddeeff0011",token))
        {
            success.StatusCode.Should().Be(HttpStatusCode.OK);
            success.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await success.Content.ReadFromJsonAsync<LabRequestSubmissionDto>(token)).Should().BeEquivalentTo(receipt);
        }
        using(var invalid=await Send(client,route,"Key/Bad",receipt.Version,token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var missingVersion=await Send(client,route,"Key",null,token))
            missingVersion.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using(var mismatch=await Send(client,route,"Mismatch","AABBCCDDEEFF0011",token))
        {
            mismatch.StatusCode.Should().Be(HttpStatusCode.Conflict);
            mismatch.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await mismatch.Content.ReadAsStringAsync(token)).Should().Contain("LAB_REQUEST_IDEMPOTENCY_CONFLICT");
        }

        // Independently exercise the concrete generic generated dispatch path with an actor fixture.
        var current=new Mock<ICurrentUser>();
        current.SetupGet(x=>x.IsAuthenticated).Returns(true);
        current.SetupGet(x=>x.UserId).Returns(42);
        using var direct=factory.WithWebHostBuilder(builder=>builder.ConfigureTestServices(services=>services.AddSingleton(current.Object)));
        using var scope=direct.Services.CreateScope();
        var mediator=scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        (await mediator.Send<SubmitLabRequestCommand,Result<LabRequestSubmissionDto,RequestError>>(
            new(org,id,"Key",new("AABBCCDDEEFF0011")),token)).ShouldSucceed().Should().BeSameAs(receipt);
        (await mediator.Send<SubmitLabRequestCommand,Result<LabRequestSubmissionDto,RequestError>>(
            new(org,id,"Mismatch",new("AABBCCDDEEFF0011")),token)).ShouldFail().Error.Code.Should().Be("LAB_REQUEST_IDEMPOTENCY_CONFLICT");
        (await mediator.Send<SubmitLabRequestCommand,Result<LabRequestSubmissionDto,RequestError>>(
            new(org,id,null,new("AABBCCDDEEFF0011")),token)).ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        repository.VerifyAll();
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client,string route,string key,string? version,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,route) { Content=JsonContent.Create(new SubmitLabRequestBody(version)) };
        request.Headers.TryAddWithoutValidation("Idempotency-Key",key);
        return await client.SendAsync(request,token);
    }

    private static string CreateToken(string key)
    {
        static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
        var header=B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp=DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload=B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"42\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac=new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header+"."+payload)))}";
    }
}
