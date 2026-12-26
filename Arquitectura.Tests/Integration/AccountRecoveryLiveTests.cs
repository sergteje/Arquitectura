using System.Data;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using BuildingBlocks.Infrastructure.Notifications;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Auth.Contracts;
using Modules.Auth.Services;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed partial class AuthLifecycleLiveTests
{
    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task Recovery_UsesPurposeBoundSingleUseTokensAndRevokesSessions()
    {
        var ct = TestContext.Current.CancellationToken;
        var mailbox = new FakeAccountMailbox();
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
            builder.UseSetting("Auth:AccountRecovery:Enabled", "true");
            builder.UseSetting("Auth:AccountRecovery:FrontendOrigin", "http://localhost:5173");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(mailbox);
            });
        });
        using var client = factory.CreateClient();

        var email = $"recovery-{Guid.NewGuid():N}@example.invalid";
        var disabledEmail = $"disabled-{Guid.NewGuid():N}@example.invalid";
        var original = Guid.NewGuid().ToString();
        using var registeredResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, original, "Recovery", "Fixture"), ct);
        registeredResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var account = await registeredResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(account);
        account.User.EmailConfirmed.Should().BeFalse();

        using var secondLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, original), ct);
        secondLogin.StatusCode.Should().Be(HttpStatusCode.OK, "unverified existing accounts can still sign in");
        var second = await secondLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(second);

        using var disabledResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(disabledEmail, original, "Disabled", "Fixture"), ct);
        var disabled = await disabledResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(disabled);

        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using (var disable = connection.CreateCommand())
        {
            disable.CommandText = "UPDATE dbo.Users SET IsActive=0 WHERE Id=@id";
            disable.Parameters.Add("@id", SqlDbType.Int).Value = disabled.User.Id;
            (await disable.ExecuteNonQueryAsync(ct)).Should().Be(1);
        }

        // All valid-format addresses get the same accepted response, including
        // unknown and disabled accounts. The in-memory channel preserves order.
        var unknown = $"unknown-{Guid.NewGuid():N}@example.invalid";
        foreach (var address in new[] { unknown, disabledEmail, email })
        {
            using var requested = await client.PostAsJsonAsync("/api/auth/request-password-reset",
                new RequestPasswordReset(address), ct);
            requested.StatusCode.Should().Be(HttpStatusCode.Accepted);
            (await requested.Content.ReadAsStringAsync(ct)).Should().BeEmpty();
        }
        var expiredToken = await mailbox.ReadTokenAsync(email, "reset", ct);
        await using (var expire = connection.CreateCommand())
        {
            expire.CommandText = """
                UPDATE dbo.UserAccountTokens SET CreatedAt=DATEADD(MINUTE,-30,SYSUTCDATETIME()),
                    ExpiresAt=DATEADD(MINUTE,-1,SYSUTCDATETIME()) WHERE UserId=@id AND Purpose=1
                """;
            expire.Parameters.Add("@id", SqlDbType.Int).Value = account.User.Id;
            (await expire.ExecuteNonQueryAsync(ct)).Should().Be(1);
        }
        using var expired = await client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(expiredToken, Guid.NewGuid().ToString()), ct);
        await AssertProblem(expired, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);

        using var anonymousVerify = await client.PostAsync("/api/auth/request-email-verification", null, ct);
        anonymousVerify.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var verificationRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/request-email-verification");
        verificationRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
        using var requestedVerification = await client.SendAsync(verificationRequest, ct);
        requestedVerification.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var verification = await mailbox.ReadTokenAsync(email, "verify", ct);
        using var wrongPurpose = await client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(verification, Guid.NewGuid().ToString()), ct);
        await AssertProblem(wrongPurpose, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);
        var verifyOne = client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(verification), ct);
        var verifyTwo = client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(verification), ct);
        await Task.WhenAll(verifyOne, verifyTwo);
        using var verifiedOne = await verifyOne;
        using var verifiedTwo = await verifyTwo;
        new[] { verifiedOne.StatusCode, verifiedTwo.StatusCode }.Count(status => status == HttpStatusCode.NoContent).Should().Be(1);
        await AssertProblem(verifiedOne.StatusCode == HttpStatusCode.NoContent ? verifiedTwo : verifiedOne,
            HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);
        using var verifyReplay = await client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(verification), ct);
        await AssertProblem(verifyReplay, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);

        using var requestReset = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        requestReset.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var reset = await mailbox.ReadTokenAsync(email, "reset", ct);
        await using (var hash = connection.CreateCommand())
        {
            hash.CommandText = "SELECT TokenHash FROM dbo.UserAccountTokens WHERE UserId=@id AND Purpose=1";
            hash.Parameters.Add("@id", SqlDbType.Int).Value = account.User.Id;
            var stored = (string)(await hash.ExecuteScalarAsync(ct))!;
            Assert.True(stored == AccountToken.Hash(reset) && stored != reset, "Only the token hash may persist.");
        }
        using var wrongVerify = await client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(reset), ct);
        await AssertProblem(wrongVerify, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);

        var next = Guid.NewGuid().ToString();
        var alternate = Guid.NewGuid().ToString();
        var resetOne = client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(reset, next), ct);
        var resetTwo = client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(reset, alternate), ct);
        await Task.WhenAll(resetOne, resetTwo);
        using var one = await resetOne;
        using var two = await resetTwo;
        new[] { one.StatusCode, two.StatusCode }.Count(status => status == HttpStatusCode.NoContent).Should().Be(1);
        await AssertProblem(one.StatusCode == HttpStatusCode.NoContent ? two : one,
            HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);

        foreach (var session in new[] { account, second })
        {
            using var revoked = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshTokenRequest(session.RefreshToken), ct);
            revoked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        using var rejectedLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, original), ct);
        rejectedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var winningPassword = one.StatusCode == HttpStatusCode.NoContent ? next : alternate;
        using var acceptedLogin = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, winningPassword), ct);
        acceptedLogin.StatusCode.Should().Be(HttpStatusCode.OK);
        var signedIn = await acceptedLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(signedIn);
        signedIn.User.EmailConfirmed.Should().BeTrue();
        using var replay = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(reset, original), ct);
        await AssertProblem(replay, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);

        // A current-password change and a previously issued reset link cannot
        // both win. Reset invalidates sessions; change invalidates pending reset tokens.
        using var requestRace = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        requestRace.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var raceToken = await mailbox.ReadTokenAsync(email, "reset", ct);
        var byChange = Guid.NewGuid().ToString();
        var byReset = Guid.NewGuid().ToString();
        var changeTask = Change(client, signedIn.AccessToken, winningPassword, byChange, ct);
        var recoveryTask = client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(raceToken, byReset), ct);
        await Task.WhenAll(changeTask, recoveryTask);
        using var changed = await changeTask;
        using var recovered = await recoveryTask;
        new[] { changed.StatusCode, recovered.StatusCode }.Count(status => status == HttpStatusCode.NoContent).Should().Be(1);
        if (changed.StatusCode == HttpStatusCode.NoContent)
            await AssertProblem(recovered, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);
        else
            await AssertProblem(changed, HttpStatusCode.Unauthorized, "AUTH_SESSION_STALE", ct);
        using var finalLogin = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, changed.StatusCode == HttpStatusCode.NoContent ? byChange : byReset), ct);
        finalLogin.StatusCode.Should().Be(HttpStatusCode.OK);

        // Simulate a future account email update (there is no profile mutation
        // endpoint in the lab yet). A link for the former email cannot reset it.
        var finalAccount = await finalLogin.Content.ReadFromJsonAsync<AuthResponse>(ct);
        Assert.NotNull(finalAccount);
        using var formerAddress = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        formerAddress.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var formerToken = await mailbox.ReadTokenAsync(email, "reset", ct);
        var newEmail = $"changed-{Guid.NewGuid():N}@example.invalid";
        await using (var update = connection.CreateCommand())
        {
            update.CommandText = "UPDATE dbo.Users SET Email=@email, EmailConfirmed=0 WHERE Id=@id";
            update.Parameters.Add("@email", SqlDbType.NVarChar, 255).Value = newEmail;
            update.Parameters.Add("@id", SqlDbType.Int).Value = account.User.Id;
            (await update.ExecuteNonQueryAsync(ct)).Should().Be(1);
        }
        using var invalidated = await client.PostAsJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest(formerToken, Guid.NewGuid().ToString()), ct);
        await AssertProblem(invalidated, HttpStatusCode.BadRequest, "AUTH_ACCOUNT_TOKEN_INVALID", ct);
        using var renamedLogin = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(newEmail, changed.StatusCode == HttpStatusCode.NoContent ? byChange : byReset), ct);
        renamedLogin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class FakeAccountMailbox : IEmailSender
    {
        private readonly Channel<EmailMessage> messages = Channel.CreateUnbounded<EmailMessage>();

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) =>
            messages.Writer.WriteAsync(message, cancellationToken).AsTask();

        public async Task<string> ReadTokenAsync(string expectedRecipient, string action, CancellationToken ct)
        {
            var message = await messages.Reader.ReadAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(15), ct);
            Assert.True(message.Recipients.SequenceEqual([expectedRecipient]), "Account mail was delivered to the wrong synthetic recipient.");
            var marker = $"http://localhost:5173/login#{action}=";
            var start = message.TextBody.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(start >= 0, "The expected purpose-specific link was missing.");
            var token = message.TextBody.Substring(start + marker.Length, 64);
            Assert.True(AccountToken.IsWellFormed(token), "The generated token is malformed.");
            return token;
        }
    }
}
