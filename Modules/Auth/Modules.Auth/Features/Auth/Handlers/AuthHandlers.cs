using BuildingBlocks.Abstractions.Mediator;
using Modules.Auth.Contracts;
using Modules.Auth.Domain;
using Modules.Auth.Errors;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Auth.Features.Auth.Handlers;

/// <summary>Handles <see cref="LoginCommand"/>.</summary>
/// <param name="userRepository">The user repository.</param>
/// <param name="jwtTokenService">The token service.</param>
/// <param name="timeProvider">The UTC clock for refresh-token expiry.</param>
public sealed class LoginCommandHandler(
    IUserRepository userRepository,
    IJwtTokenService jwtTokenService,
    TimeProvider timeProvider)
    : IRequestHandler<LoginCommand, AuthResponse>
{
    private static readonly TimeSpan RefreshTokenExpiration = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async ValueTask<Result<AuthResponse, RequestError>> Handle(
        LoginCommand request,
        CancellationToken cancellationToken)
    {
        var result = await userRepository.GetByEmailAsync(request.Request.Email, cancellationToken)
            .MapErrorAsync(
                (_, _) => ValueTask.FromResult(AuthErrors.InvalidCredentials()),
                cancellationToken)
            .EnsureAsync(
                (user, _) => ValueTask.FromResult(
                    PasswordHasher.Verify(request.Request.Password, user.PasswordHash)),
                AuthErrors.InvalidCredentials(),
                cancellationToken)
            .EnsureAsync(
                (user, _) => ValueTask.FromResult(user.IsActive),
                AuthErrors.AccountDisabled(),
                cancellationToken)
            .BindAsync(
                (user, token) => UpdateAndRespond(user, request.Request.Password, token),
                cancellationToken);

        return result.ToRequestResult();
    }

    private async ValueTask<Result<AuthResponse>> UpdateAndRespond(
        User user,
        string password,
        CancellationToken cancellationToken)
    {
        var expectedPasswordHash = user.PasswordHash;
        if (PasswordHasher.NeedsRehash(user.PasswordHash))
        {
            user.PasswordHash = PasswordHasher.Hash(password);
        }

        var sessionId = Guid.NewGuid();
        var refreshToken = jwtTokenService.GenerateRefreshToken();

        return (await userRepository.StartSessionAsync(user, expectedPasswordHash, sessionId,
                RefreshTokenHash.Compute(refreshToken), timeProvider.GetUtcNow().UtcDateTime.Add(RefreshTokenExpiration), cancellationToken))
            .MapError(_ => AuthErrors.UpdateFailed())
            .Ensure(static started => started, AuthErrors.InvalidCredentials())
            .Map(_ =>
            {
                var issued = jwtTokenService.IssueAccessToken(user.Id, user.Email, sessionId: sessionId);
                return new AuthResponse(issued.Token, refreshToken, issued.ExpiresAtUtc, ToDto(user));
            });
    }

    internal static UserDto ToDto(User user) =>
        new(user.Id, user.Email, user.FirstName, user.LastName, user.PhoneNumber) { EmailConfirmed = user.EmailConfirmed };
}

/// <summary>Handles <see cref="RegisterCommand"/>.</summary>
/// <param name="userRepository">The user repository.</param>
/// <param name="jwtTokenService">The token service.</param>
/// <param name="timeProvider">The UTC clock for refresh-token expiry.</param>
public sealed class RegisterCommandHandler(IUserRepository userRepository, IJwtTokenService jwtTokenService, TimeProvider timeProvider)
    : IRequestHandler<RegisterCommand, AuthResponse>
{
    private static readonly TimeSpan RefreshTokenExpiration = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async ValueTask<Result<AuthResponse, RequestError>> Handle(
        RegisterCommand request,
        CancellationToken cancellationToken)
    {
        var result = await userRepository.ExistsAsync(request.Request.Email, cancellationToken)
            .MapErrorAsync(
                (_, _) => ValueTask.FromResult(AuthErrors.LookupFailed()),
                cancellationToken)
            .EnsureAsync(
                (exists, _) => ValueTask.FromResult(!exists),
                AuthErrors.EmailExists(),
                cancellationToken)
            .BindAsync(
                (_, token) => CreateAndRespond(request, token),
                cancellationToken);

        return result.ToRequestResult();
    }

    private async ValueTask<Result<AuthResponse>> CreateAndRespond(
        RegisterCommand request,
        CancellationToken cancellationToken)
    {
        var user = new User
        {
            Email = request.Request.Email,
            PasswordHash = PasswordHasher.Hash(request.Request.Password),
            FirstName = request.Request.FirstName,
            LastName = request.Request.LastName,
            CreatedBy = request.Request.Email
        };

        var sessionId = Guid.NewGuid();
        var refreshToken = jwtTokenService.GenerateRefreshToken();
        return (await userRepository.CreateAsync(user, sessionId, RefreshTokenHash.Compute(refreshToken),
                timeProvider.GetUtcNow().UtcDateTime.Add(RefreshTokenExpiration), cancellationToken))
            .MapError(_ => AuthErrors.CreateFailed())
            .Map(created => BuildResponse(created, refreshToken, sessionId));
    }

    private AuthResponse BuildResponse(User user, string refreshToken, Guid sessionId)
    {
        var issued = jwtTokenService.IssueAccessToken(user.Id, user.Email, sessionId: sessionId);
        return new AuthResponse(issued.Token, refreshToken, issued.ExpiresAtUtc, LoginCommandHandler.ToDto(user));
    }
}

/// <summary>Handles <see cref="RefreshTokenCommand"/>.</summary>
/// <param name="userRepository">The user repository.</param>
/// <param name="jwtTokenService">The token service.</param>
/// <param name="timeProvider">The UTC clock for refresh-token expiry.</param>
public sealed class RefreshTokenCommandHandler(IUserRepository userRepository, IJwtTokenService jwtTokenService, TimeProvider timeProvider)
    : IRequestHandler<RefreshTokenCommand, RefreshTokenResponse>
{
    private static readonly TimeSpan RefreshTokenExpiration = TimeSpan.FromDays(7);

    /// <inheritdoc />
    public async ValueTask<Result<RefreshTokenResponse, RequestError>> Handle(
        RefreshTokenCommand request,
        CancellationToken cancellationToken)
    {
        var refreshToken = jwtTokenService.GenerateRefreshToken();
        var result = await userRepository.RotateRefreshTokenAsync(
            RefreshTokenHash.Compute(request.Request.RefreshToken),
            RefreshTokenHash.Compute(refreshToken),
            timeProvider.GetUtcNow().UtcDateTime.Add(RefreshTokenExpiration),
            cancellationToken);

        return result.Map(session =>
        {
            var issued = jwtTokenService.IssueAccessToken(session.UserId, session.Email, sessionId: session.SessionId);
            return new RefreshTokenResponse(issued.Token, refreshToken, issued.ExpiresAtUtc);
        }).ToRequestResult();
    }
}

/// <summary>Handles <see cref="LogoutCommand"/>.</summary>
/// <param name="userRepository">The user repository.</param>
public sealed class LogoutCommandHandler(IUserRepository userRepository)
    : IRequestHandler<LogoutCommand, Unit>
{
    /// <inheritdoc />
    public async ValueTask<Result<Unit, RequestError>> Handle(
        LogoutCommand request,
        CancellationToken cancellationToken)
    {
        var result = await userRepository.RevokeRefreshTokenAsync(request.UserId, request.SessionId, cancellationToken);
        return result.MapError(_ => AuthErrors.LogoutFailed()).ToUnitResult().ToUnitRequestResult();
    }
}

/// <summary>Changes the authenticated user's password and invalidates their refresh credentials.</summary>
public sealed class ChangePasswordCommandHandler(IUserRepository userRepository)
    : IRequestHandler<ChangePasswordCommand, Unit>
{
    /// <inheritdoc />
    public async ValueTask<Result<Unit, RequestError>> Handle(
        ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var result = await userRepository.GetActiveSessionPasswordHashAsync(request.UserId, request.SessionId, cancellationToken)
            .EnsureAsync((hash, _) => ValueTask.FromResult(
                PasswordHasher.Verify(request.Request.CurrentPassword, hash)),
                AuthErrors.CurrentPasswordIncorrect(), cancellationToken)
            .EnsureAsync((_, _) => ValueTask.FromResult(
                !string.Equals(request.Request.CurrentPassword, request.Request.NewPassword, StringComparison.Ordinal)),
                AuthErrors.PasswordUnchanged(), cancellationToken)
            .BindAsync(async (hash, token) =>
            {
                token.ThrowIfCancellationRequested();
                return (await userRepository.ChangePasswordAsync(request.UserId, request.SessionId, hash,
                        PasswordHasher.Hash(request.Request.NewPassword), token))
                    .Ensure(static changed => changed, AuthErrors.SessionStale());
            }, cancellationToken);

        return result.ToUnitResult().ToUnitRequestResult();
    }
}
