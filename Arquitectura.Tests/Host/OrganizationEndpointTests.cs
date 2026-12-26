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
using Modules.Organizations.Contracts;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationEndpointTests
{
    [Fact]
    public async Task BrowserBearerRoutesUseActorAndExplicitScopeNotRequestIdentity()
    {
        const long id = 9007199254740993L;
        var token = TestContext.Current.CancellationToken;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<OrganizationMembershipDto>>.Success([new(id.ToString(), "Fixture")]));
        repository.Setup(x => x.HasMembershipAsync(42, id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.HasMembershipAsync(42, 99, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", key);
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services => services.AddSingleton(repository.Object));
        });
        using var client = factory.CreateClient();
        using (var anonymous = await client.GetAsync("/api/organizations", token))
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        using (var list = await client.GetAsync("/api/organizations?userId=99", token))
        {
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var memberships = await list.Content.ReadFromJsonAsync<List<OrganizationMembershipDto>>(token);
            memberships.Should().ContainSingle().Which.OrganizationId.Should().Be(id.ToString());
        }
        using (var resolve = await client.GetAsync($"/api/organizations/{id}/context", token))
        {
            resolve.StatusCode.Should().Be(HttpStatusCode.OK);
            var context = await resolve.Content.ReadFromJsonAsync<OrganizationContextDto>(token);
            context!.OrganizationId.Should().Be(id.ToString());
        }
        using (var denied = await client.GetAsync("/api/organizations/99/context?userId=99", token))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await denied.Content.ReadAsStringAsync(token)).Should().Contain("ORGANIZATION_NOT_FOUND");
        }
        using (var invalid = await client.GetAsync("/api/organizations/0/context", token))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        repository.VerifyAll();
    }

    [Fact]
    public async Task WorkContextRoutesBindSignedActor()
    {
        var token=TestContext.Current.CancellationToken;
        var key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository=new Mock<IWorkContextRepository>(MockBehavior.Strict);
        repository.Setup(x=>x.ExecuteAsync(10,42,It.IsAny<WorkContextOperation>(),It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<WorkContextDto>.Success(new([],[],[],[],[],[])));
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>{
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",key);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>services.AddSingleton(repository.Object));
        });
        using var client=factory.CreateClient();
        using(var anonymous=await client.GetAsync("/api/organizations/10/work-context",token))
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",CreateToken(key));
        using(var read=await client.GetAsync("/api/organizations/10/work-context?actorUserId=99",token))
            read.StatusCode.Should().Be(HttpStatusCode.OK);
        using(var write=await client.PostAsJsonAsync("/api/organizations/10/work-context",new WorkContextMutation("branch","Fixture"),token))
            write.StatusCode.Should().Be(HttpStatusCode.OK);
        repository.Verify(x=>x.ExecuteAsync(10,42,It.IsAny<WorkContextOperation>(),It.IsAny<CancellationToken>()),Times.Exactly(2));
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
