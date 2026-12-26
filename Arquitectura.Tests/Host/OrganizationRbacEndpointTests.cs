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
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using Xunit;
using static BuildingBlocks.Abstractions.Identity.OrganizationPermissionCodes;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationRbacEndpointTests
{
    [Fact]
    public async Task MapsEveryEndpointToSignedActorAndDecimalStringContracts()
    {
        const long org = 9007199254740993L;
        const long role = long.MaxValue;
        var token = TestContext.Current.CancellationToken;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository = new Mock<IOrganizationRbacRepository>(MockBehavior.Strict);
        repository.Setup(x => x.PermissionsAsync(org, 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<OrganizationPermissionDto>>.Success([new(ReadRequests)]));
        repository.Setup(x => x.RolesAsync(org, 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<OrganizationRoleDto>>.Success([new(role.ToString(), "Role", [new(ReadRequests)])]));
        repository.Setup(x => x.MembersAsync(org, 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<OrganizationMemberDto>>.Success([new(43, true, [new(role.ToString())])]));
        repository.Setup(x => x.SetRoleAsync(org, 42, null, "Role", It.IsAny<List<string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<OrganizationRoleRefDto>.Success(new(role.ToString())));
        repository.Setup(x => x.SetRoleAsync(org, 42, role, "Role", It.IsAny<List<string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<OrganizationRoleRefDto>.Failure(OrganizationErrors.Forbidden()));
        repository.Setup(x => x.SetMemberAsync(org, 42, 43, true, It.IsAny<List<string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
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
        var prefix = $"/api/organizations/{org}";
        using (var anonymous = await client.GetAsync($"{prefix}/permissions", token))
        {
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            anonymous.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key));
        client.DefaultRequestHeaders.Add("X-User-Id", "99");
        client.DefaultRequestHeaders.Add("X-Organization-Id", "99");
        using (var result = await client.GetAsync($"{prefix}/permissions?actorUserId=99", token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.OK);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await result.Content.ReadFromJsonAsync<List<OrganizationPermissionDto>>(token))!.Single().Code.Should().Be(ReadRequests);
        }
        using (var result = await client.GetAsync($"{prefix}/roles", token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.OK);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await result.Content.ReadFromJsonAsync<List<OrganizationRoleDto>>(token))!.Single().RoleId.Should().Be(role.ToString());
        }
        using (var result = await client.GetAsync($"{prefix}/members", token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.OK);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await result.Content.ReadFromJsonAsync<List<OrganizationMemberDto>>(token))!.Single().Roles.Single().RoleId.Should().Be(role.ToString());
        }
        using (var result = await client.PostAsJsonAsync($"{prefix}/roles", new SetOrganizationRoleRequest("Role", [ReadRequests]), token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.Created);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
            result.Headers.Location!.ToString().Should().EndWith($"/roles/{role}");
            (await result.Content.ReadFromJsonAsync<OrganizationRoleRefDto>(token))!.RoleId.Should().Be(role.ToString());
        }
        using (var result = await client.PutAsJsonAsync($"{prefix}/roles/{role}", new SetOrganizationRoleRequest("Role", []), token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await result.Content.ReadAsStringAsync(token)).Should().Contain("ORGANIZATION_FORBIDDEN");
        }
        using (var result = await client.PutAsJsonAsync($"{prefix}/members/43", new SetOrganizationMemberRequest(true, [role.ToString()]), token))
        {
            result.StatusCode.Should().Be(HttpStatusCode.NoContent);
            result.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        repository.VerifyAll();
    }

    [Fact]
    public async Task SettingsEndpointsDispatchSignedScope()
    {
        const long org=9007199254740993L;
        var token=TestContext.Current.CancellationToken;
        var key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository=new Mock<IOrganizationSettingsRepository>(MockBehavior.Strict);
        var dto=new OrganizationSettingsDto("11","1122334455667788",false,50,false,50);
        repository.Setup(x=>x.ReadAsync(org,42,11,It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationSettingsDto>.Success(dto));
        repository.Setup(x=>x.WriteAsync(org,42,11,It.IsAny<byte[]>(),false,50,It.IsAny<CancellationToken>())).ReturnsAsync(Result<OrganizationSettingsDto>.Success(dto));
        var route=$"/api/organizations/{org}/settings?branchId=11";
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",key);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>services.AddSingleton(repository.Object));
        });
        using var client=factory.CreateClient();
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",CreateToken(key));
        using var response=await client.GetAsync(route,token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<OrganizationSettingsDto>(token)).Should().Be(dto);
        using var write=await client.PutAsJsonAsync(route,new SetOrganizationSettingsRequest("0000000000000000",false,50),token);
        write.StatusCode.Should().Be(HttpStatusCode.OK);
        (await write.Content.ReadFromJsonAsync<OrganizationSettingsDto>(token)).Should().Be(dto);
        repository.VerifyAll();
    }

    [Fact]
    public async Task SeriesEndpointsDispatchSignedScope()
    {
        const long org=9007199254740993L;
        var token=TestContext.Current.CancellationToken;
        var key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository=new Mock<IDocumentSeriesRepository>(MockBehavior.Strict);
        var dto=new DocumentSeriesDto("11","LAB",0,"1122334455667788");
        repository.Setup(x=>x.ReadAsync(org,42,11,It.IsAny<CancellationToken>())).ReturnsAsync(Result<DocumentSeriesDto>.Success(dto));
        repository.Setup(x=>x.WriteAsync(org,42,11,"LAB",It.IsAny<byte[]>(),It.IsAny<CancellationToken>())).ReturnsAsync(Result<DocumentSeriesDto>.Success(dto));
        var route=$"/api/organizations/{org}/document-series/11";
        using var root=new WebApplicationFactory<global::Program>();
        using var factory=root.WithWebHostBuilder(builder=>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection"," ");
            builder.UseSetting("Jwt:Key",key);
            builder.UseSetting("ApiKey:Key",Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services=>services.AddSingleton(repository.Object));
        });
        using var client=factory.CreateClient();
        client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",CreateToken(key));
        using var response=await client.GetAsync(route,token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<DocumentSeriesDto>(token)).Should().Be(dto);
        using var write=await client.PutAsJsonAsync(route,new SetDocumentSeriesRequest("LAB","0000000000000000"),token);
        write.StatusCode.Should().Be(HttpStatusCode.OK);
        (await write.Content.ReadFromJsonAsync<DocumentSeriesDto>(token)).Should().Be(dto);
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
