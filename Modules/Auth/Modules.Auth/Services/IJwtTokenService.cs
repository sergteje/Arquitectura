using ResulTus;

namespace Modules.Auth.Services;

/// <summary>The identity carried by a validated access or refresh token.</summary>
/// <param name="UserId">The user identifier.</param>
/// <param name="Email">The user e-mail.</param>
public sealed record TokenIdentity(int UserId, string Email);

/// <summary>
/// A single issued credential and the exact expiry encoded in its JWT.
/// Kept out of public response contracts; ordinary string formatting must not reveal the credential.
/// </summary>
public sealed class IssuedAccessToken(string token, DateTime expiresAtUtc)
{
    /// <summary>The serialized JWT.</summary>
    public string Token { get; } = token;

    /// <summary>The UTC expiry encoded in the token's exp claim.</summary>
    public DateTime ExpiresAtUtc { get; } = expiresAtUtc;
}

/// <summary>
/// Issues and validates the tokens used by the Auth module.
/// </summary>
public interface IJwtTokenService
{
    /// <summary>Configured access token lifetime.</summary>
    TimeSpan AccessTokenLifetime { get; }

    /// <summary>Creates a signed access token.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="email">The user e-mail.</param>
    /// <param name="role">An optional role claim.</param>
    /// <param name="sessionId">The stable authentication session identifier.</param>
    /// <returns>The serialized JWT.</returns>
    string GenerateAccessToken(int userId, string email, string? role = null, Guid? sessionId = null);

    /// <summary>Issues a signed access token and its exact encoded expiry together.</summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="email">The user e-mail.</param>
    /// <param name="role">An optional role claim.</param>
    /// <param name="sessionId">The stable authentication session identifier.</param>
    /// <returns>The serialized JWT and its UTC expiry.</returns>
    IssuedAccessToken IssueAccessToken(int userId, string email, string? role = null, Guid? sessionId = null);

    /// <summary>Creates an opaque refresh token.</summary>
    /// <returns>The refresh token.</returns>
    string GenerateRefreshToken();

    /// <summary>Validates a token and extracts its identity claims.</summary>
    /// <param name="token">The token to validate.</param>
    /// <returns>The token identity, or a failure when the token is invalid.</returns>
    Result<TokenIdentity> ValidateToken(string token);
}
