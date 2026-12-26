using Modules.Auth.Domain;
using Modules.Auth.Contracts;
using Modules.Auth.Services;
using ResulTus;

namespace Modules.Auth.Persistence;

/// <summary>
/// Persistence port for user accounts. Implemented by the module infrastructure over stored procedures.
/// </summary>
public interface IUserRepository
{
    /// <summary>Loads a user by e-mail.</summary>
    /// <param name="email">The e-mail to look up.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The user, or a not-found error.</returns>
    Task<Result<User>> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Loads a user by identifier.</summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The user, or a not-found error.</returns>
    Task<Result<User>> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Atomically replaces a valid opaque refresh token hash and returns the owner.</summary>
    Task<Result<SessionIdentity>> RotateRefreshTokenAsync(string oldHash, string newHash, DateTime expiresAt,
        CancellationToken cancellationToken = default);

    /// <summary>Revokes only the authenticated session's refresh credential.</summary>
    Task<Result<bool>> RevokeRefreshTokenAsync(int userId, Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Loads the password verifier only for an active account and active signed session.</summary>
    Task<Result<string>> GetActiveSessionPasswordHashAsync(int userId, Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Changes the verified password and revokes every refresh session atomically.</summary>
    Task<Result<bool>> ChangePasswordAsync(int userId, Guid sessionId, string expectedPasswordHash,
        string newPasswordHash, CancellationToken cancellationToken = default);

    /// <summary>Lists only active own sessions after checking the signed session.</summary>
    Task<Result<IReadOnlyList<OwnSessionDto>>> GetOwnSessionsAsync(int userId, Guid currentSessionId,
        CancellationToken cancellationToken = default);

    /// <summary>Atomically rechecks the signed session and revokes the requested own scope.</summary>
    Task<Result<SessionRevocationOutcome>> RevokeOwnSessionsAsync(int userId, Guid currentSessionId,
        SessionRevocationMode mode, Guid? targetSessionId, CancellationToken cancellationToken = default);

    /// <summary>Issues a purpose-bound verifier if the account and issuance conditions permit; returns the trusted recipient or null.</summary>
    Task<Result<string?>> IssueAccountTokenAsync(AccountTokenPurpose purpose, string tokenHash, string? email,
        int? userId, Guid? sessionId, CancellationToken cancellationToken = default);

    /// <summary>Atomically consumes a reset verifier, updates the password and revokes refresh sessions.</summary>
    Task<Result<bool>> ResetPasswordAsync(string tokenHash, string newPasswordHash, CancellationToken cancellationToken = default);

    /// <summary>Atomically consumes an email verifier and confirms the account email.</summary>
    Task<Result<bool>> VerifyEmailAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Creates a user and its first authentication session atomically.</summary>
    /// <param name="user">The user to create.</param>
    /// <param name="sessionId">The first session's stable identifier.</param>
    /// <param name="refreshHash">The opaque token verifier.</param>
    /// <param name="expiresAt">The refresh credential expiration (UTC).</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The created user.</returns>
    Task<Result<User>> CreateAsync(User user, Guid sessionId, string refreshHash, DateTime expiresAt,
        CancellationToken cancellationToken = default);

    /// <summary>Updates the verified login and creates a separate session atomically.</summary>
    Task<Result<bool>> StartSessionAsync(User user, string expectedPasswordHash, Guid sessionId,
        string refreshHash, DateTime expiresAt, CancellationToken cancellationToken = default);

    /// <summary>Checks whether an e-mail is already registered.</summary>
    /// <param name="email">The e-mail to check.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns><c>true</c> when the e-mail exists.</returns>
    Task<Result<bool>> ExistsAsync(string email, CancellationToken cancellationToken = default);
}

/// <summary>Identity of the session atomically rotated in persistence.</summary>
public sealed record SessionIdentity(Guid SessionId, int UserId, string Email);

/// <summary>Stable persistence outcomes for an own-session revocation.</summary>
public enum SessionRevocationOutcome
{
    Stale = 0,
    Success = 1,
    TargetUnavailable = 2,
    InvalidRequest = 3
}
