using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Auth.Contracts;

/// <summary>Authenticates a user and starts a session.</summary>
/// <param name="Request">The submitted credentials.</param>
public record LoginCommand(LoginRequest Request) : ICommand<AuthResponse>;

/// <summary>Registers a new user and starts a session.</summary>
/// <param name="Request">The registration payload.</param>
public record RegisterCommand(RegisterRequest Request) : ICommand<AuthResponse>;

/// <summary>Rotates the access and refresh tokens.</summary>
/// <param name="Request">The refresh payload.</param>
public record RefreshTokenCommand(RefreshTokenRequest Request) : ICommand<RefreshTokenResponse>;

/// <summary>Revokes the authenticated session's refresh token.</summary>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="SessionId">The session identifier carried by the signed access token.</param>
public record LogoutCommand(int UserId, Guid SessionId) : ICommand<Unit>;


/// <summary>Changes the signed-in user's password and revokes their refresh sessions.</summary>
public record ChangePasswordCommand(int UserId, Guid SessionId, ChangePasswordRequest Request) : ICommand<Unit>;

/// <summary>JWT claim names shared by Auth token issuance and endpoints.</summary>
public static class AuthTokenClaims
{
    /// <summary>Stable session identifier, distinct from the per-token jti.</summary>
    public const string SessionId = "session_id";
}
