using System.Net;
using BuildingBlocks.Abstractions.Mediator;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Auth.Contracts;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class AccountRecoveryEndpointTests
{
    [Fact]
    public async Task AccountRecoveryRoutes_UseGenericRequestResponsesAndRequireSignedVerificationSession()
    {
        var ct = TestContext.Current.CancellationToken;
        var requests = new Mock<IAccountRecoveryRequests>();
        requests.SetupGet(x => x.Enabled).Returns(true);
        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.VerifyEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAccountRecoveryRequests>();
                services.AddSingleton(requests.Object);
                services.RemoveAll<IUserRepository>();
                services.AddScoped(_ => repository.Object);
            });
        });
        using var client = factory.CreateClient();
        var email = $"recovery-{Guid.NewGuid():N}@example.invalid";
        using var accepted = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await accepted.Content.ReadAsStringAsync(ct)).Should().BeEmpty();
        requests.Verify(x => x.RequestPasswordReset(email), Times.Once);

        using var badEmail = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset("invalid"), ct);
        badEmail.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var noAuth = await client.PostAsync("/api/auth/request-email-verification", null, ct);
        noAuth.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var scope = factory.Services.CreateScope();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        using var noSid = new HttpRequestMessage(HttpMethod.Post, "/api/auth/request-email-verification");
        noSid.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt.GenerateAccessToken(1, email));
        using var denied = await client.SendAsync(noSid, ct);
        denied.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var sid = Guid.NewGuid();
        using var signed = new HttpRequestMessage(HttpMethod.Post, "/api/auth/request-email-verification");
        signed.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt.GenerateAccessToken(1, email, sessionId: sid));
        using var verifiedRequest = await client.SendAsync(signed, ct);
        verifiedRequest.StatusCode.Should().Be(HttpStatusCode.Accepted);
        requests.Verify(x => x.RequestEmailVerification(1, sid), Times.Once);

        var rawToken = AccountToken.Generate();
        var newPassword = Guid.NewGuid().ToString();
        using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(rawToken, newPassword), ct);
        reset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        repository.Verify(x => x.ResetPasswordAsync(AccountToken.Hash(rawToken),
            It.Is<string>(hash => hash != newPassword && hash.StartsWith("PBKDF2$", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
        using var verify = await client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest(rawToken), ct);
        verify.StatusCode.Should().Be(HttpStatusCode.NoContent);
        repository.Verify(x => x.VerifyEmailAsync(AccountToken.Hash(rawToken), It.IsAny<CancellationToken>()), Times.Once);

        using var badToken = await client.PostAsJsonAsync("/api/auth/verify-email", new VerifyEmailRequest("invalid"), ct);
        badToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var weakPassword = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(rawToken, "abc"), ct);
        weakPassword.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Exercise the alternate, concrete-request generated overload as a
        // consumer: it must enforce exactly the same validation before any
        // lookup, dispatch or credential update.
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        var unknownEmail = await mediator.Send<RequestPasswordResetCommand, Result<Unit, RequestError>>(
            new RequestPasswordResetCommand(new RequestPasswordReset("invalid")), ct);
        unknownEmail.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var missingSid = await mediator.Send<RequestEmailVerificationCommand, Result<Unit, RequestError>>(
            new RequestEmailVerificationCommand(1, Guid.Empty), ct);
        missingSid.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var invalidReset = await mediator.Send<ResetPasswordCommand, Result<Unit, RequestError>>(
            new ResetPasswordCommand(new ResetPasswordRequest(rawToken, "abc")), ct);
        invalidReset.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var invalidVerification = await mediator.Send<VerifyEmailCommand, Result<Unit, RequestError>>(
            new VerifyEmailCommand(new VerifyEmailRequest("bad")), ct);
        invalidVerification.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");

        requests.Verify(x => x.RequestPasswordReset(email), Times.Once);
        requests.Verify(x => x.RequestEmailVerification(1, It.IsAny<Guid>()), Times.Once);
        repository.Verify(x => x.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(x => x.VerifyEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await mediator.Send<RequestPasswordResetCommand, Result<Unit, RequestError>>(
                    new RequestPasswordResetCommand(new RequestPasswordReset(email)), cancellation.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await mediator.Send<ResetPasswordCommand, Result<Unit, RequestError>>(
                    new ResetPasswordCommand(new ResetPasswordRequest(rawToken, newPassword)), cancellation.Token));
        }
        requests.Verify(x => x.RequestPasswordReset(email), Times.Once);
        repository.Verify(x => x.ResetPasswordAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        (await mediator.Send<RequestPasswordResetCommand, Result<Unit, RequestError>>(
            new RequestPasswordResetCommand(new RequestPasswordReset(email)), ct)).ShouldSucceed();
        (await mediator.Send<RequestEmailVerificationCommand, Result<Unit, RequestError>>(
            new RequestEmailVerificationCommand(1, sid), ct)).ShouldSucceed();
        (await mediator.Send<ResetPasswordCommand, Result<Unit, RequestError>>(
            new ResetPasswordCommand(new ResetPasswordRequest(rawToken, newPassword)), ct)).ShouldSucceed();
        (await mediator.Send<VerifyEmailCommand, Result<Unit, RequestError>>(
            new VerifyEmailCommand(new VerifyEmailRequest(rawToken)), ct)).ShouldSucceed();
    }

    [Fact]
    public async Task DisabledRecovery_IsGenericAndRateLimitedWithoutMailOrDatabase()
    {
        var ct = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.UseSetting("Auth:AccountRecovery:Enabled", "false");
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1");
        });
        using var client = factory.CreateClient();
        var email = $"disabled-{Guid.NewGuid():N}@example.invalid";
        using var first = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        using var second = await client.PostAsJsonAsync("/api/auth/request-password-reset", new RequestPasswordReset(email), ct);
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }
}
