using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed partial class AuthLifecycleLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task RegistrationLoginRotationReplayExpiryAndLogout_UseActualPersistence()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:AccessTokenMinutes", "3");
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var client = factory.CreateClient();
        var email = $"auth-live-{Guid.NewGuid():N}@example.invalid";
        const string password = "Local-test-fixture!42";

        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, password, "Integration", "Fixture"), token);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var registered = await registration.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(registered);
        AssertAccessLifetime(registered.AccessToken, registered.ExpiresAt);
        var registrationSessionId = SessionId(registered.AccessToken);

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT RefreshTokenHash FROM dbo.UserSessions WHERE UserId=@id AND SessionId=@session";
            read.Parameters.Add("@id", SqlDbType.Int).Value = registered.User.Id;
            read.Parameters.Add("@session", SqlDbType.UniqueIdentifier).Value = registrationSessionId;
            var stored = (string?)await read.ExecuteScalarAsync(token);
            stored.Should().StartWith("sha256:").And.NotBe(registered.RefreshToken);
        }

        using var firstRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(registered.RefreshToken), token);
        firstRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var stillLoggedIn = await firstRefresh.Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
        Assert.NotNull(stillLoggedIn);
        AssertAccessLifetime(stillLoggedIn.AccessToken, stillLoggedIn.ExpiresAt);
        SessionId(stillLoggedIn.AccessToken).Should().Be(registrationSessionId);
        using var firstReplay = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(registered.RefreshToken), token);
        firstReplay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), token);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(session);
        AssertAccessLifetime(session.AccessToken, session.ExpiresAt);
        var loginSessionId = SessionId(session.AccessToken);
        loginSessionId.Should().NotBe(registrationSessionId);
        // Login from another device cannot replace the original session.
        using var independentRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(stillLoggedIn.RefreshToken), token);
        independentRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var independent = await independentRefresh.Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
        Assert.NotNull(independent);
        AssertAccessLifetime(independent.AccessToken, independent.ExpiresAt);

        // Repeated independent, simultaneous HTTP requests race the same SQL CAS.
        // Every round must have one winner and strict 401 losers (never a deadlock).
        var winner = new RefreshTokenResponse(session.AccessToken, session.RefreshToken, session.ExpiresAt);
        for (var round = 0; round < 4; round++)
        {
            var previousRefresh = winner.RefreshToken;
            var attempts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
                client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(previousRefresh), token)));
            try
            {
                attempts.Count(response => response.StatusCode == HttpStatusCode.OK).Should().Be(1);
                attempts.Count(response => response.StatusCode == HttpStatusCode.Unauthorized).Should().Be(3);
                var next = await attempts.Single(response => response.StatusCode == HttpStatusCode.OK)
                    .Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
                Assert.NotNull(next);
                winner = next;
            }
            finally
            {
                foreach (var response in attempts) response.Dispose();
            }
            winner.RefreshToken.Should().NotBe(previousRefresh);
            AssertAccessLifetime(winner.AccessToken, winner.ExpiresAt);
            SessionId(winner.AccessToken).Should().Be(loginSessionId);
        }

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", winner.AccessToken);
        using var loggedOut = await client.SendAsync(logout, token);
        loggedOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var revoked = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(winner.RefreshToken), token);
        revoked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // Logging out one session leaves the other device's credentials intact.
        using var otherStillWorks = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(independent.RefreshToken), token);
        otherStillWorks.StatusCode.Should().Be(HttpStatusCode.OK);
        var remaining = await otherStillWorks.Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
        Assert.NotNull(remaining);
        using var competingLogout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        competingLogout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", remaining.AccessToken);
        var rotateTask = client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(remaining.RefreshToken), token);
        var logoutTask = client.SendAsync(competingLogout, token);
        await Task.WhenAll(rotateTask, logoutTask);
        using var rotated = await rotateTask;
        using var revokedConcurrent = await logoutTask;
        revokedConcurrent.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Assert.Contains(rotated.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized });
        if (rotated.StatusCode == HttpStatusCode.OK)
        {
            var rotatedSession = await rotated.Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
            Assert.NotNull(rotatedSession);
            using var rejectedRotation = await client.PostAsJsonAsync("/api/auth/refresh",
                new RefreshTokenRequest(rotatedSession.RefreshToken), token);
            rejectedRotation.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        using var rejectedOriginal = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshTokenRequest(remaining.RefreshToken), token);
        rejectedOriginal.StatusCode.Should().Be(HttpStatusCode.Unauthorized);


        using var secondLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), token);
        secondLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var expiring = await secondLogin.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(expiring);
        await using (var expire = connection.CreateCommand())
        {
            expire.CommandText = "UPDATE dbo.UserSessions SET ExpiresAt=DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE SessionId=@session";
            expire.Parameters.Add("@session", SqlDbType.UniqueIdentifier).Value = SessionId(expiring.AccessToken);
            (await expire.ExecuteNonQueryAsync(token)).Should().Be(1);
        }
        using var expired = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(expiring.RefreshToken), token);
        expired.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task ProductionBrowserLoginAndRead_UseJwtWhileJobsRequireDedicatedMachineKey()
    {
        var token = TestContext.Current.CancellationToken;
        var machineKey = Guid.NewGuid().ToString("N");
        var jobsKey = Guid.NewGuid().ToString("N");
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            // Production middleware and authorization against the isolated CI database,
            // not a real production deployment or real service credentials.
            builder.UseEnvironment("Production");
            builder.UseSetting("ApiKey:Key", machineKey);
            builder.UseSetting("Jobs:Api:Key", jobsKey);
            builder.UseSetting("Jobs:Api:Enabled", "true");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
        });
        using var client = factory.CreateClient();
        var email = $"production-boundary-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString("N") + "Aa1!";

        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, password, "Production", "Fixture"), token);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);

        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), token);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginJson = await login.Content.ReadAsStringAsync(token);
        Assert.False(loginJson.Contains(machineKey, StringComparison.Ordinal)
            || loginJson.Contains(jobsKey, StringComparison.Ordinal), "Machine credentials appeared in browser login response.");
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(session);

        using var anonymousRead = await client.GetAsync("/api/weatherforecast/", token);
        anonymousRead.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var userRead = new HttpRequestMessage(HttpMethod.Get, "/api/weatherforecast/");
        userRead.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var read = await client.SendAsync(userRead, token);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        var readJson = await read.Content.ReadAsStringAsync(token);
        Assert.False(readJson.Contains(machineKey, StringComparison.Ordinal)
            || readJson.Contains(jobsKey, StringComparison.Ordinal), "Machine credentials appeared in authenticated browser response.");

        using var anonymousJobs = await client.GetAsync("/api/jobs/stats", token);
        anonymousJobs.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var userJobs = new HttpRequestMessage(HttpMethod.Get, "/api/jobs/stats");
        userJobs.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var rejectedUser = await client.SendAsync(userJobs, token);
        rejectedUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var generalJobs = new HttpRequestMessage(HttpMethod.Get, "/api/jobs/stats");
        generalJobs.Headers.Add("X-API-Key", machineKey);
        using var rejectedMachine = await client.SendAsync(generalJobs, token);
        rejectedMachine.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var adminJobs = new HttpRequestMessage(HttpMethod.Get, "/api/jobs/stats");
        adminJobs.Headers.Add("X-API-Key", jobsKey);
        using var acceptedAdmin = await client.SendAsync(adminJobs, token);
        acceptedAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static Guid SessionId(string accessToken) =>
        Guid.Parse(new JwtSecurityTokenHandler().ReadJwtToken(accessToken).Claims
            .Single(claim => claim.Type == AuthTokenClaims.SessionId).Value);

    private static void AssertAccessLifetime(string accessToken, DateTime expiresAt)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        expiresAt.Kind.Should().Be(DateTimeKind.Utc);
        jwt.ValidTo.Should().Be(expiresAt);
        jwt.ValidTo.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(3), TimeSpan.FromSeconds(10));
    }
}
