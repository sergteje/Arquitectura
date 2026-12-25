using System.Security.Cryptography;
using System.Text;

namespace Modules.Auth.Services;

/// <summary>Stores an irreversible verifier rather than the opaque refresh credential.</summary>
internal static class RefreshTokenHash
{
    internal static string Compute(string token) =>
        "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
