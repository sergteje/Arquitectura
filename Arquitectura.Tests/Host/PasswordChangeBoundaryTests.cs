using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class PasswordChangeBoundaryTests
{
    [Fact]
    public async Task SignedBearerWithoutLiveSessionClaim_CannotReachPasswordRepository()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = CreateFactory(root, repository.Object);
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var issuer = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();

        foreach (var session in new Guid?[] { null, Guid.Empty })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password")
            {
                Content = JsonContent.Create(new ChangePasswordRequest(Guid.NewGuid().ToString(), Guid.NewGuid().ToString()))
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
                issuer.GenerateAccessToken(1, "fixture@example.invalid", sessionId: session));
            using var response = await client.SendAsync(request, ct);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GeneratedTypedMediatorDispatch_UsesSameValidationAndPasswordHandler()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = 1;
        var session = Guid.NewGuid();
        var current = Guid.NewGuid().ToString();
        var replacement = Guid.NewGuid().ToString();
        var hash = PasswordHasher.Hash(current);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetActiveSessionPasswordHashAsync(userId, session, ct))
            .ReturnsAsync(Result<string>.Success(hash));
        repository.Setup(x => x.ChangePasswordAsync(userId, session, hash,
                It.Is<string>(newHash => newHash != hash && PasswordHasher.Verify(replacement, newHash)), ct))
            .ReturnsAsync(Result<bool>.Success(true));
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = CreateFactory(root, repository.Object);
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        // The application adapter uses Send<TResponse>; the source-generated
        // concrete-request overload must never bypass the contract validator.
        var invalid = await mediator.Send<ChangePasswordCommand, Result<Unit, RequestError>>(
            new ChangePasswordCommand(userId, session, new ChangePasswordRequest(current, "abc")), ct);
        var error = invalid.ShouldFail();
        error.Error.Code.Should().Be("VALIDATION_ERROR");
        error.ValidationErrors.Should().NotBeNull();
        error.ValidationErrors!.Issues.Select(issue => issue.Field).Should().Contain("Request.NewPassword");
        repository.VerifyNoOtherCalls();

        var valid = await mediator.Send<ChangePasswordCommand, Result<Unit, RequestError>>(
            new ChangePasswordCommand(userId, session, new ChangePasswordRequest(current, replacement)), ct);
        valid.ShouldSucceed();
        repository.VerifyAll();
    }

    private static WebApplicationFactory<global::Program> CreateFactory(
        WebApplicationFactory<global::Program> root, IUserRepository repository) =>
        root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:PermitLimit", "1000");
            builder.UseSetting("RateLimiting:auth:PermitLimit", "1000");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IUserRepository>();
                services.AddScoped(_ => repository);
            });
        });
}
