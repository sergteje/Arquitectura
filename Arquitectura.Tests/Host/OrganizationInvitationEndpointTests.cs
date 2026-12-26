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

public sealed class OrganizationInvitationEndpointTests
{
    [Fact]
    public async Task MapsInvitationRoutesToSignedActorAndNeverPlacesSecretInLocation()
    {
        const long org = 9007199254740993L;
        const string invitationId = "9223372036854775807";
        var token = TestContext.Current.CancellationToken;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expiry = DateTimeOffset.UtcNow.AddHours(24);
        byte[]? issuedHash = null;
        var repository = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListInvitationsAsync(org, 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<OrganizationInvitationDto>>.Success([new(invitationId, 43, 42, expiry, "pending", [])]));
        repository.Setup(x => x.IssueInvitationAsync(org, 42, 43, It.IsAny<List<string?>>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .Callback<long, int, int, List<string?>, byte[], CancellationToken>((_, _, _, _, hash, _) => issuedHash = hash.ToArray())
            .ReturnsAsync(Result<OrganizationInvitationReceiptDto>.Success(new(invitationId, expiry)));
        repository.Setup(x => x.AcceptInvitationAsync(org, 43,
                It.Is<byte[]>(hash => issuedHash != null && CryptographicOperations.FixedTimeEquals(hash, issuedHash)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<OrganizationContextDto>.Success(new(org.ToString())));
        repository.Setup(x => x.RevokeInvitationAsync(org, 42, long.MaxValue, It.IsAny<CancellationToken>()))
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
        using var issuer = factory.CreateClient();
        using var target = factory.CreateClient();
        var prefix = $"/api/organizations/{org}/invitations";

        using (var anonymous = await target.GetAsync(prefix, token))
            anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        issuer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key, 42));
        issuer.DefaultRequestHeaders.Add("X-User-Id", "999");
        target.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(key, 43));
        target.DefaultRequestHeaders.Add("X-User-Id", "42");
        using (var list = await issuer.GetAsync(prefix, token))
        {
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            list.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await list.Content.ReadFromJsonAsync<List<OrganizationInvitationDto>>(token))!.Single().InvitationId.Should().Be(invitationId);
        }

        string secret;
        using (var issued = await issuer.PostAsJsonAsync(prefix, new IssueOrganizationInvitationRequest(43, []), token))
        {
            issued.StatusCode.Should().Be(HttpStatusCode.Created);
            issued.Headers.CacheControl!.NoStore.Should().BeTrue();
            var value = (await issued.Content.ReadFromJsonAsync<OrganizationInvitationIssuedDto>(token))!;
            value.InvitationId.Should().Be(invitationId);
            value.OrganizationId.Should().Be(org.ToString());
            secret = value.Token;
            Assert.True(secret.Length == 64, "Invitation response must contain the one-time token.");
            Assert.False(issued.Headers.Location!.ToString().Contains(secret, StringComparison.Ordinal), "Token leaked into Location.");
        }

        using (var accepted = await target.PostAsJsonAsync(prefix + "/accept", new AcceptOrganizationInvitationRequest(secret), token))
        {
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
            accepted.Headers.CacheControl!.NoStore.Should().BeTrue();
            var context = (await accepted.Content.ReadFromJsonAsync<OrganizationContextDto>(token))!;
            context.OrganizationId.Should().Be(org.ToString());
        }
        using (var revoked = await issuer.DeleteAsync($"{prefix}/{invitationId}", token))
        {
            revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
            revoked.Headers.CacheControl!.NoStore.Should().BeTrue();
        }
        repository.VerifyAll();
    }

    private static string CreateToken(string key, int userId)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"{userId}\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }
}
