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
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OwnSessionEndpointTests
{
    [Fact]
    public async Task SignedSessionBoundaryAndTypedMediator_EnforceIdentityAndScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var sid = Guid.NewGuid();
        var other = Guid.NewGuid();
        var staleSid = Guid.NewGuid();
        var target = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var sessions = new[] { new OwnSessionDto(sid, DateTime.UtcNow.AddDays(1), true), new OwnSessionDto(other, DateTime.UtcNow.AddDays(1), false) };
        repository.Setup(x => x.GetOwnSessionsAsync(1, sid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<OwnSessionDto>>.Success(sessions));
        repository.Setup(x => x.GetOwnSessionsAsync(1, staleSid, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<OwnSessionDto>>.Success([]));
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.Individual, target, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(SessionRevocationOutcome.TargetUnavailable));
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.Individual, other, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(SessionRevocationOutcome.Success));
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.Others, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(SessionRevocationOutcome.Success));
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.All, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(SessionRevocationOutcome.Success));
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, staleSid, SessionRevocationMode.All, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(SessionRevocationOutcome.Stale));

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
                services.RemoveAll<IUserRepository>();
                services.AddScoped(_ => repository.Object);
            });
        });
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        var email = "fixture@example.invalid";

        using var anonymous = await client.GetAsync("/api/auth/sessions", ct);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        foreach (var missing in new Guid?[] { null, Guid.Empty })
        {
            var signed = jwt.GenerateAccessToken(1, email, sessionId: missing);
            using var invalidList = await Send(client, HttpMethod.Get, "/api/auth/sessions", signed, ct);
            invalidList.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            using var invalidRevoke = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke-all", signed, ct);
            invalidRevoke.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        repository.VerifyNoOtherCalls();

        var currentToken = jwt.GenerateAccessToken(1, email, sessionId: sid);
        var staleToken = jwt.GenerateAccessToken(1, email, sessionId: staleSid);
        using var list = await Send(client, HttpMethod.Get, "/api/auth/sessions", currentToken, ct);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var projection = await list.Content.ReadFromJsonAsync<OwnSessionDto[]>(ct);
        Assert.NotNull(projection);
        projection.Should().HaveCount(2);
        using var staleList = await Send(client, HttpMethod.Get, "/api/auth/sessions", staleToken, ct);
        staleList.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var unavailable = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke", currentToken, ct, target);
        unavailable.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var invalidTarget = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke", currentToken, ct, Guid.Empty);
        invalidTarget.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var individual = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke", currentToken, ct, other);
        individual.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var revokeOthers = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke-others", currentToken, ct);
        revokeOthers.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var revokeAll = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke-all", currentToken, ct);
        revokeAll.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var staleRevoke = await Send(client, HttpMethod.Post, "/api/auth/sessions/revoke-all", staleToken, ct);
        staleRevoke.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        repository.VerifyAll();

        // The concrete ResulTus dispatch overload must enforce the same
        // contract validation, not just the application adapter's overload.
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        var invalidQuery = await mediator.Send<GetOwnSessionsQuery, Result<IReadOnlyList<OwnSessionDto>, RequestError>>(
            new GetOwnSessionsQuery(1, Guid.Empty), ct);
        invalidQuery.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var invalidMode = await mediator.Send<RevokeOwnSessionsCommand, Result<Unit, RequestError>>(
            new RevokeOwnSessionsCommand(1, sid, (SessionRevocationMode)99), ct);
        invalidMode.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var invalidScope = await mediator.Send<RevokeOwnSessionsCommand, Result<Unit, RequestError>>(
            new RevokeOwnSessionsCommand(1, sid, SessionRevocationMode.All, other), ct);
        invalidScope.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        repository.VerifyNoOtherCalls();

        (await mediator.Send<GetOwnSessionsQuery, Result<IReadOnlyList<OwnSessionDto>, RequestError>>(
            new GetOwnSessionsQuery(1, sid), ct)).ShouldSucceed().Should().HaveCount(2);
        (await mediator.Send<RevokeOwnSessionsCommand, Result<Unit, RequestError>>(
            new RevokeOwnSessionsCommand(1, sid, SessionRevocationMode.Others), ct)).ShouldSucceed();
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path,
        string token, CancellationToken ct, Guid? targetSession = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (targetSession is { } id) request.Content = JsonContent.Create(new RevokeSessionRequest(id));
        return await client.SendAsync(request, ct);
    }
}
