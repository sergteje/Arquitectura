using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.Notifications.Contracts;
using Modules.Notifications.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationNotificationEndpointTests
{
    [Fact]
    public async Task MapsSignedInboxAndHeaderOnlyLongPollingWithoutPublicCaching()
    {
        const long org = 9007199254740993L;
        const string notificationId = "9223372036854775807";
        var ct = TestContext.Current.CancellationToken;
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(org, 42, null, 30, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Success(new(
                [new(notificationId, "9007199254740995", "lab-request.created", DateTimeOffset.UtcNow, false)], null, "1")));
        repository.Setup(x => x.MarkReadAsync(org, 42, long.MaxValue, It.IsAny<CancellationToken>()))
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
        var inbox = $"/api/organizations/{org}/notifications";
        const string negotiate = "/api/organizations/notifications-hub/negotiate?negotiateVersion=1";
        using(var unauthenticated = await client.GetAsync(inbox, ct))
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using(var noBearer = await client.PostAsync(negotiate, null, ct))
            noBearer.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var headerToken = CreateToken(key, 42);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", headerToken);
        client.DefaultRequestHeaders.Add("X-User-Id", "999");
        using (var list = await client.GetAsync(inbox, ct))
        {
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            list.Headers.CacheControl!.NoStore.Should().BeTrue();
            var value = (await list.Content.ReadFromJsonAsync<OrganizationNotificationPageDto>(ct))!;
            value.Items.Single().NotificationId.Should().Be(notificationId);
            value.UnreadCount.Should().Be("1");
            value.NextBeforeId.Should().BeNull();
        }
        using (var invalid = await client.GetAsync(inbox + "?beforeId=01", ct))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var marked = await client.PutAsync(inbox + "/" + notificationId + "/read", null, ct))
            marked.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Query credentials are explicitly rejected even if a valid signed header is also present.
        // Never place a real credential in this URL; the marker is synthetic and cannot authenticate.
        using (var invalidQuery = await client.PostAsync(negotiate + "&access_token=fixture-query-marker", null, ct))
        {
            invalidQuery.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            invalidQuery.Headers.CacheControl!.NoStore.Should().BeTrue();
            (await invalidQuery.Content.ReadAsStringAsync(ct)).Should().Contain("NOTIFICATION_INVALID").And.NotContain("fixture-query-marker");
        }
        using (var negotiated = await client.PostAsync(negotiate, null, ct))
        {
            negotiated.StatusCode.Should().Be(HttpStatusCode.OK);
            negotiated.Headers.CacheControl!.NoStore.Should().BeTrue();
            using var body = JsonDocument.Parse(await negotiated.Content.ReadAsStringAsync(ct));
            var transports = body.RootElement.GetProperty("availableTransports").EnumerateArray()
                .Select(x => x.GetProperty("transport").GetString()).ToArray();
            transports.Should().Equal("LongPolling");
            Assert.True(body.RootElement.TryGetProperty("connectionToken", out var protocolId)
                && protocolId.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(protocolId.GetString()),
                "SignalR negotiation must supply its protocol connection id.");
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
