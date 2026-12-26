using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Auth.Contracts;
using Modules.Auth.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed partial class AuthLifecycleLiveTests
{
    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task OwnSessionManagement_IsScopedToLiveSignedIdentityAndSurvivesRotationRaces()
    {
        var ct = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var client = factory.CreateClient();
        var email = $"sessions-{Guid.NewGuid():N}@example.invalid";
        var foreignEmail = $"foreign-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString();
        using var registration = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, password, "Sessions", "Fixture"), ct);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var account = await registration.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(account);
        using var secondLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), ct);
        var second = await secondLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(second);
        using var foreignRegistration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(foreignEmail, password, "Foreign", "Fixture"), ct);
        var foreign = await foreignRegistration.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(foreign);

        using var anonymous = await client.GetAsync("/api/auth/sessions", ct);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var listed = await SessionRequest(client, HttpMethod.Get, "/api/auth/sessions", account.AccessToken, ct);
        listed.StatusCode.Should().Be(HttpStatusCode.OK);
        var sessions = await listed.Content.ReadFromJsonAsync<OwnSessionDto[]>(ct);
        Assert.NotNull(sessions);
        sessions.Select(s => s.Id).Should().BeEquivalentTo(new[] { SessionId(account.AccessToken), SessionId(second.AccessToken) });
        sessions.Single(s => s.IsCurrent).Id.Should().Be(SessionId(account.AccessToken));
        Assert.All(sessions, session => Assert.Equal(DateTimeKind.Utc, session.ExpiresAt.Kind));
        using (var json = JsonDocument.Parse(await listed.Content.ReadAsStringAsync(ct)))
        {
            foreach (var row in json.RootElement.EnumerateArray())
                row.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(new[] { "id", "expiresAt", "isCurrent" });
        }

        // A malformed repository call must never turn a targeted revoke into
        // a broad revoke, even if a future internal caller bypasses validation.
        using (var scope = factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var invalid = await repository.RevokeOwnSessionsAsync(account.User.Id, SessionId(account.AccessToken),
                SessionRevocationMode.All, SessionId(second.AccessToken), ct);
            invalid.ShouldSucceed().Should().Be(SessionRevocationOutcome.InvalidRequest);
        }

        // Foreign, unknown and expired/missing identifiers are intentionally indistinguishable.
        foreach (var target in new[] { SessionId(foreign.AccessToken), Guid.NewGuid() })
        {
            using var forbidden = await SessionRequest(client, HttpMethod.Post, "/api/auth/sessions/revoke", account.AccessToken, ct, target);
            await AssertProblem(forbidden, HttpStatusCode.NotFound, "AUTH_SESSION_UNAVAILABLE", ct);
        }
        using var foreignList = await SessionRequest(client, HttpMethod.Get, "/api/auth/sessions", foreign.AccessToken, ct);
        var onlyForeign = await foreignList.Content.ReadFromJsonAsync<OwnSessionDto[]>(ct);
        Assert.NotNull(onlyForeign);
        onlyForeign.Single().Id.Should().Be(SessionId(foreign.AccessToken));

        // A concurrent rotation of the targeted session either precedes its
        // revocation or fails. No newly rotated refresh can escape the delete.
        var rotate = client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(second.RefreshToken), ct);
        var revoke = SessionRequest(client, HttpMethod.Post, "/api/auth/sessions/revoke", account.AccessToken, ct, SessionId(second.AccessToken));
        await Task.WhenAll(rotate, revoke);
        using var rotated = await rotate;
        using var revoked = await revoke;
        revoked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Assert.Contains(rotated.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized });
        if (rotated.StatusCode == HttpStatusCode.OK)
        {
            var racing = await rotated.Content.ReadFromJsonAsync<RefreshTokenResponse>(ct);
            Assert.NotNull(racing);
            using var racedRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(racing.RefreshToken), ct);
            racedRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        using var staleList = await SessionRequest(client, HttpMethod.Get, "/api/auth/sessions", second.AccessToken, ct);
        await AssertProblem(staleList, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);
        using var staleRevoke = await SessionRequest(client, HttpMethod.Post, "/api/auth/sessions/revoke-all", second.AccessToken, ct);
        await AssertProblem(staleRevoke, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);

        using var again = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), ct);
        var third = await again.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(third);
        using var others = await SessionRequest(client, HttpMethod.Post, "/api/auth/sessions/revoke-others", account.AccessToken, ct);
        others.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var thirdRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(third.RefreshToken), ct);
        thirdRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var currentRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(account.RefreshToken), ct);
        currentRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var current = await currentRefresh.Content.ReadFromJsonAsync<RefreshTokenResponse>(ct);
        Assert.NotNull(current);

        using var all = await SessionRequest(client, HttpMethod.Post, "/api/auth/sessions/revoke-all", current.AccessToken, ct);
        all.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var staleCurrent = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(current.RefreshToken), ct);
        staleCurrent.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var staleActor = await SessionRequest(client, HttpMethod.Get, "/api/auth/sessions", current.AccessToken, ct);
        await AssertProblem(staleActor, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);
        // Existing ordinary access JWTs naturally expire; the sensitive management
        // endpoints are checked against the actual signed session immediately.
        using var oldRead = await SessionRequest(client, HttpMethod.Get, "/api/weatherforecast/", current.AccessToken, ct);
        oldRead.StatusCode.Should().Be(HttpStatusCode.OK);

        using var foreignRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(foreign.RefreshToken), ct);
        foreignRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        using var newLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), ct);
        newLogin.StatusCode.Should().Be(HttpStatusCode.OK, "revocation removes existing sessions, not the password");
    }

    private static async Task<HttpResponseMessage> SessionRequest(HttpClient client, HttpMethod method, string path,
        string accessToken, CancellationToken ct, Guid? targetSession = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (targetSession is { } id) request.Content = JsonContent.Create(new RevokeSessionRequest(id));
        return await client.SendAsync(request, ct);
    }
}
