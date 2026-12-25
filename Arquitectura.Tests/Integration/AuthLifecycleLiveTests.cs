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

public sealed class AuthLifecycleLiveTests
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

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "SELECT RefreshToken FROM dbo.Users WHERE Id = @id";
            read.Parameters.Add("@id", SqlDbType.Int).Value = registered.User.Id;
            var stored = (string?)await read.ExecuteScalarAsync(token);
            stored.Should().StartWith("sha256:").And.NotBe(registered.RefreshToken);
        }

        using var firstRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(registered.RefreshToken), token);
        firstRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
        using var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), token);
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = await login.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(session);

        // Independent simultaneous HTTP requests race the same SQL compare-and-swap.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(session.RefreshToken), token)));
        RefreshTokenResponse? winner;
        try
        {
            attempts.Count(response => response.StatusCode == HttpStatusCode.OK).Should().Be(1);
            attempts.Count(response => response.StatusCode == HttpStatusCode.Unauthorized).Should().Be(1);
            winner = await attempts.Single(response => response.StatusCode == HttpStatusCode.OK)
                .Content.ReadFromJsonAsync<RefreshTokenResponse>(token);
        }
        finally
        {
            foreach (var response in attempts) response.Dispose();
        }
        Assert.NotNull(winner);
        winner.RefreshToken.Should().NotBe(session.RefreshToken);
        AssertAccessLifetime(winner.AccessToken, winner.ExpiresAt);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", winner.AccessToken);
        using var loggedOut = await client.SendAsync(logout, token);
        loggedOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var revoked = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(winner.RefreshToken), token);
        revoked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var secondLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password), token);
        secondLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var expiring = await secondLogin.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(expiring);
        await using (var expire = connection.CreateCommand())
        {
            expire.CommandText = "UPDATE dbo.Users SET RefreshTokenExpiresAt = DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE Id=@id";
            expire.Parameters.Add("@id", SqlDbType.Int).Value = expiring.User.Id;
            (await expire.ExecuteNonQueryAsync(token)).Should().Be(1);
        }
        using var expired = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(expiring.RefreshToken), token);
        expired.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static void AssertAccessLifetime(string accessToken, DateTime expiresAt)
    {
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        jwt.ValidTo.Should().BeCloseTo(expiresAt.ToUniversalTime(), TimeSpan.FromSeconds(2));
        jwt.ValidTo.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(3), TimeSpan.FromSeconds(10));
    }
}
