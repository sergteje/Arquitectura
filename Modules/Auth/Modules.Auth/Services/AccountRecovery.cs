using System.Security.Cryptography;

namespace Modules.Auth.Services;

/// <summary>Purpose-bound account action tokens.</summary>
public enum AccountTokenPurpose : byte
{
    /// <summary>Password recovery, separate from refresh credentials.</summary>
    PasswordReset = 1,
    /// <summary>Verifies ownership of the account email address.</summary>
    EmailVerification = 2
}

/// <summary>Requests asynchronous account-link delivery without disclosing identity existence.</summary>
public interface IAccountRecoveryRequests
{
    /// <summary>Whether the explicitly enabled development capability is available.</summary>
    bool Enabled { get; }

    /// <summary>Accepts a reset request without blocking on account lookup or SMTP.</summary>
    void RequestPasswordReset(string email);

    /// <summary>Accepts a verification request identified by the signed session.</summary>
    void RequestEmailVerification(int userId, Guid sessionId);
}

/// <summary>Cryptographically random account-link tokens. Only the irreversible verifier is persisted.</summary>
public static class AccountToken
{
    /// <summary>Creates a 256-bit opaque URL-safe credential.</summary>
    public static string Generate() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Validates the transport shape before hashing or database work.</summary>
    public static bool IsWellFormed(string? token) => token is { Length: 64 } && token.All(Uri.IsHexDigit);

    /// <summary>Computes a token verifier suitable for the account-action table.</summary>
    public static string Hash(string token) => RefreshTokenHash.Compute(token);
}
