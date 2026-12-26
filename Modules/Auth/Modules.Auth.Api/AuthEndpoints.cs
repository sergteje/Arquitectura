using System.Security.Claims;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Auth.Contracts;

namespace Modules.Auth.Api;

/// <summary>Minimal API endpoints owned by the Auth module.</summary>
public static class AuthEndpoints
{
    /// <summary>Maps the Auth module endpoints.</summary>
    /// <param name="app">The endpoint route builder.</param>
    /// <returns>The same endpoint route builder.</returns>
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth")
            .WithTags("Authentication")
            .RequireRateLimiting("auth");

        group.MapPost("/login", async (LoginRequest request, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new LoginCommand(request), cancellationToken)).ToHttpResult())
            .AllowAnonymous()
            .Produces<AuthResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/register", async (
                RegisterRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(new RegisterCommand(request), cancellationToken);

                return result.Match<IResult>(
                    value => Results.Json(value, statusCode: StatusCodes.Status201Created),
                    error => error.ToProblemHttpResult());
            })
            .AllowAnonymous()
            .Produces<AuthResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", async (
                RefreshTokenRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
                (await sender.Send(new RefreshTokenCommand(request), cancellationToken)).ToHttpResult())
            .AllowAnonymous()
            .Produces<RefreshTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", async (
                ICurrentUser currentUser,
                ClaimsPrincipal principal,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (!Guid.TryParse(principal.FindFirst(AuthTokenClaims.SessionId)?.Value, out var sessionId))
                    return CommonErrors.AuthRequired().ToProblemHttpResult();

                return await currentUser.UserIdResult.Match(
                    async userId => (await sender.Send(new LogoutCommand(userId, sessionId), cancellationToken))
                        .ToNoContentHttpResult(),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/change-password", async (
                ChangePasswordRequest request,
                ICurrentUser currentUser,
                ClaimsPrincipal principal,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                if (!Guid.TryParse(principal.FindFirst(AuthTokenClaims.SessionId)?.Value, out var sessionId)
                    || sessionId == Guid.Empty)
                    return CommonErrors.AuthRequired().ToProblemHttpResult();

                return await currentUser.UserIdResult.Match(
                    async userId => (await sender.Send(new ChangePasswordCommand(userId, sessionId, request), cancellationToken))
                        .ToNoContentHttpResult(),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapGet("/sessions", async (
                ICurrentUser currentUser, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
            {
                if (!TryReadSessionId(principal, out var currentSessionId))
                    return CommonErrors.AuthRequired().ToProblemHttpResult();

                return await currentUser.UserIdResult.Match(
                    async userId => (await sender.Send(new GetOwnSessionsQuery(userId, currentSessionId), cancellationToken))
                        .ToHttpResult(),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireAuthorization()
            .Produces<IReadOnlyList<OwnSessionDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sessions/revoke", (RevokeSessionRequest request, ICurrentUser currentUser, ClaimsPrincipal principal,
                ISender sender, CancellationToken cancellationToken) =>
                RevokeSessions(SessionRevocationMode.Individual, request.SessionId, currentUser, principal, sender, cancellationToken))
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sessions/revoke-others", (ICurrentUser currentUser, ClaimsPrincipal principal,
                ISender sender, CancellationToken cancellationToken) =>
                RevokeSessions(SessionRevocationMode.Others, null, currentUser, principal, sender, cancellationToken))
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/sessions/revoke-all", (ICurrentUser currentUser, ClaimsPrincipal principal,
                ISender sender, CancellationToken cancellationToken) =>
                RevokeSessions(SessionRevocationMode.All, null, currentUser, principal, sender, cancellationToken))
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/request-password-reset", async (RequestPasswordReset request, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new RequestPasswordResetCommand(request), cancellationToken)).Match<IResult>(
                    _ => Results.Accepted(), error => error.ToProblemHttpResult()))
            .AllowAnonymous()
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/reset-password", async (ResetPasswordRequest request, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new ResetPasswordCommand(request), cancellationToken)).ToNoContentHttpResult())
            .AllowAnonymous()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/request-email-verification", async (
                ICurrentUser currentUser, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken) =>
            {
                if (!Guid.TryParse(principal.FindFirst(AuthTokenClaims.SessionId)?.Value, out var sessionId) || sessionId == Guid.Empty)
                    return CommonErrors.AuthRequired().ToProblemHttpResult();

                return await currentUser.UserIdResult.Match(
                    async userId => (await sender.Send(new RequestEmailVerificationCommand(userId, sessionId), cancellationToken))
                        .Match<IResult>(_ => Results.Accepted(), error => error.ToProblemHttpResult()),
                    error => Task.FromResult(error.ToProblemHttpResult()));
            })
            .RequireAuthorization()
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status429TooManyRequests);

        group.MapPost("/verify-email", async (VerifyEmailRequest request, ISender sender, CancellationToken cancellationToken) =>
                (await sender.Send(new VerifyEmailCommand(request), cancellationToken)).ToNoContentHttpResult())
            .AllowAnonymous()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status429TooManyRequests);

        return app;
    }

    private static bool TryReadSessionId(ClaimsPrincipal principal, out Guid sessionId) =>
        Guid.TryParse(principal.FindFirst(AuthTokenClaims.SessionId)?.Value, out sessionId) && sessionId != Guid.Empty;

    private static async Task<IResult> RevokeSessions(SessionRevocationMode mode, Guid? targetSessionId,
        ICurrentUser currentUser, ClaimsPrincipal principal, ISender sender, CancellationToken cancellationToken)
    {
        if (!TryReadSessionId(principal, out var currentSessionId))
            return CommonErrors.AuthRequired().ToProblemHttpResult();

        return await currentUser.UserIdResult.Match(
            async userId => (await sender.Send(new RevokeOwnSessionsCommand(userId, currentSessionId, mode, targetSessionId),
                cancellationToken)).ToNoContentHttpResult(),
            error => Task.FromResult(error.ToProblemHttpResult()));
    }
}
