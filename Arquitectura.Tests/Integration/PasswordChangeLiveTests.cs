using System.Net;
using System.Data;
using Microsoft.Data.SqlClient;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Modules.Auth.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed partial class AuthLifecycleLiveTests
{

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task ChangePassword_RequiresCurrentSessionAndRevokesAllRefreshCredentials()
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
        var email = $"password-change-{Guid.NewGuid():N}@example.invalid";
        var oldPassword = Guid.NewGuid().ToString();
        var next = Guid.NewGuid().ToString();

        using var created = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, oldPassword, "Integration", "Fixture"), ct);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var first = await created.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(first);

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        string oldHash;
        await using (var readHash = connection.CreateCommand())
        {
            readHash.CommandText = "SELECT PasswordHash FROM dbo.Users WHERE Id=@id";
            readHash.Parameters.Add("@id", SqlDbType.Int).Value = first.User.Id;
            oldHash = (string)(await readHash.ExecuteScalarAsync(ct))!;
        }

        using var secondLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, oldPassword), ct);
        secondLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = await secondLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(second);

        using var anonymous = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(oldPassword, next), ct);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var wrong = await Change(client, first.AccessToken, Guid.NewGuid().ToString(), next, ct);
        await AssertProblem(wrong, HttpStatusCode.BadRequest, "AUTH_CURRENT_PASSWORD_INCORRECT", ct);
        using var same = await Change(client, first.AccessToken, oldPassword, oldPassword, ct);
        await AssertProblem(same, HttpStatusCode.BadRequest, "AUTH_PASSWORD_UNCHANGED", ct);
        using var weak = await Change(client, first.AccessToken, oldPassword, "abc", ct);
        weak.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        weak.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        using (var validation = JsonDocument.Parse(await weak.Content.ReadAsStringAsync(ct)))
        {
            // Contract validation uses the existing RFC 9457 field errors map,
            // not the domain Error.Code extension.
            validation.RootElement.GetProperty("errors").GetProperty("Request.NewPassword")[0]
                .GetString().Should().Be("Password must be at least 8 characters");
        }

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", second.AccessToken);
        using var loggedOut = await client.SendAsync(logout, ct);
        loggedOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var stale = await Change(client, second.AccessToken, oldPassword, next, ct);
        await AssertProblem(stale, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);

        using var otherLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, oldPassword), ct);
        var other = await otherLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(other);
        // Race the same verified credential, old-password login and refresh rotation.
        var alternate = Guid.NewGuid().ToString();
        var change1 = Change(client, first.AccessToken, oldPassword, next, ct);
        var change2 = Change(client, other.AccessToken, oldPassword, alternate, ct);
        var oldLogin = client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, oldPassword), ct);
        var rotated = client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(other.RefreshToken), ct);
        await Task.WhenAll(change1, change2, oldLogin, rotated);
        using var one = await change1;
        using var two = await change2;
        using var competingLogin = await oldLogin;
        using var competingRefresh = await rotated;
        var statuses = new[] { one.StatusCode, two.StatusCode };
        statuses.Count(s => s == HttpStatusCode.NoContent).Should().Be(1);
        statuses.Count(s => s == HttpStatusCode.Unauthorized || s == HttpStatusCode.BadRequest).Should().Be(1);

        var refreshes = new List<string> { first.RefreshToken, second.RefreshToken, other.RefreshToken };
        if (competingLogin.StatusCode == HttpStatusCode.OK)
        {
            var racing = await competingLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
            Assert.NotNull(racing);
            refreshes.Add(racing.RefreshToken);
        }
        else competingLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        if (competingRefresh.StatusCode == HttpStatusCode.OK)
        {
            var racing = await competingRefresh.Content.ReadFromJsonAsync<RefreshTokenResponse>(ct);
            Assert.NotNull(racing);
            refreshes.Add(racing.RefreshToken);
        }
        else competingRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var refresh in refreshes)
        {
            using var rejected = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(refresh), ct);
            rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // Deterministically simulate a login whose old hash was verified before the change.
        await using (var staleLogin = connection.CreateCommand())
        {
            staleLogin.CommandType = CommandType.StoredProcedure;
            staleLogin.CommandText = "dbo.sp_User_StartSession";
            staleLogin.Parameters.Add("@UserId", SqlDbType.Int).Value = first.User.Id;
            staleLogin.Parameters.Add("@ExpectedPasswordHash", SqlDbType.NVarChar, 500).Value = oldHash;
            staleLogin.Parameters.Add("@PasswordHash", SqlDbType.NVarChar, 500).Value = oldHash;
            staleLogin.Parameters.Add("@SessionId", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
            staleLogin.Parameters.Add("@RefreshTokenHash", SqlDbType.NVarChar, 71).Value = "sha256:" + new string('A', 64);
            staleLogin.Parameters.Add("@ExpiresAt", SqlDbType.DateTime2).Value = DateTime.UtcNow.AddDays(1);
            ((int)(await staleLogin.ExecuteScalarAsync(ct))!).Should().Be(0);
        }

        // Old bearer JWTs retain the existing bounded expiry policy on ordinary reads,
        // but cannot change the credential because their signed session was revoked.
        using var read = new HttpRequestMessage(HttpMethod.Get, "/api/weatherforecast/");
        read.Headers.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);
        using var readable = await client.SendAsync(read, ct);
        readable.StatusCode.Should().Be(HttpStatusCode.OK);
        using var staleAgain = await Change(client, first.AccessToken, one.StatusCode == HttpStatusCode.NoContent ? next : alternate, oldPassword, ct);
        await AssertProblem(staleAgain, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);
        using var rejectedLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, oldPassword), ct);
        rejectedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var newLogin = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, one.StatusCode == HttpStatusCode.NoContent ? next : alternate), ct);
        newLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var newSession = await newLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(newSession);

        // Logout racing the sensitive mutation either wins first (no change)
        // or follows a committed change. In neither case is a refresh retained.
        var winningPassword = one.StatusCode == HttpStatusCode.NoContent ? next : alternate;
        var finalPassword = Guid.NewGuid().ToString();
        using var lastLogout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        lastLogout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", newSession.AccessToken);
        var finalChange = Change(client, newSession.AccessToken, winningPassword, finalPassword, ct);
        var concurrentLogout = client.SendAsync(lastLogout, ct);
        await Task.WhenAll(finalChange, concurrentLogout);
        using var lastChange = await finalChange;
        using var lastLoggedOut = await concurrentLogout;
        lastLoggedOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Assert.Contains(lastChange.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.Unauthorized });
        using var lastRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(newSession.RefreshToken), ct);
        lastRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var finalLogin = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, lastChange.StatusCode == HttpStatusCode.NoContent ? finalPassword : winningPassword), ct);
        finalLogin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> Change(HttpClient client, string accessToken, string current, string next, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(new ChangePasswordRequest(current, next));
        return await client.SendAsync(request, ct);
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        body.RootElement.GetProperty("code").GetString().Should().Be(code);
    }
}
