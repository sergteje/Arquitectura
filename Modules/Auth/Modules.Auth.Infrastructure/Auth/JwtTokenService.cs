using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Modules.Auth.Contracts;
using Modules.Auth.Errors;
using Modules.Auth.Services;
using ResulTus;

namespace Modules.Auth.Infrastructure.Auth;

/// <summary>
/// Issues and validates JWT access tokens and opaque refresh tokens from configured options.
/// </summary>
/// <param name="options">The JWT options.</param>
/// <param name="timeProvider">The UTC clock used when issuing access tokens.</param>
public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider) : IJwtTokenService
{
    private readonly JwtOptions _options = options.Value;

    /// <inheritdoc />
    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(_options.AccessTokenMinutes);

    /// <inheritdoc />
    public string GenerateAccessToken(int userId, string email, string? role = null, Guid? sessionId = null) =>
        IssueAccessToken(userId, email, role, sessionId).Token;

    /// <inheritdoc />
    public IssuedAccessToken IssueAccessToken(int userId, string email, string? role = null, Guid? sessionId = null)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (sessionId.HasValue)
        {
            claims.Add(new Claim(AuthTokenClaims.SessionId, sessionId.Value.ToString("D")));
        }

        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: timeProvider.GetUtcNow().UtcDateTime.Add(AccessTokenLifetime),
            signingCredentials: credentials);

        // The JWT uses whole Unix seconds. Return its encoded expiry, not a second clock read.
        return new IssuedAccessToken(new JwtSecurityTokenHandler().WriteToken(token), token.ValidTo);
    }

    /// <inheritdoc />
    public string GenerateRefreshToken()
    {
        var randomNumber = new byte[64];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomNumber);
        return Convert.ToBase64String(randomNumber);
    }

    /// <inheritdoc />
    public Result<TokenIdentity> ValidateToken(string token)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var key = Encoding.UTF8.GetBytes(_options.Key);

            handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ValidateIssuer = true,
                ValidIssuer = _options.Issuer,
                ValidateAudience = true,
                ValidAudience = _options.Audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            }, out var validatedToken);

            var jwtToken = (JwtSecurityToken)validatedToken;
            var emailClaim = jwtToken.Claims.FirstOrDefault(claim => claim.Type == JwtRegisteredClaimNames.Email)?.Value;

            return int.TryParse(jwtToken.Subject, out var id) && !string.IsNullOrWhiteSpace(emailClaim)
                ? Result<TokenIdentity>.Success(new TokenIdentity(id, emailClaim))
                : Result<TokenIdentity>.Failure(AuthErrors.InvalidRefreshToken());
        }
        catch
        {
            return Result<TokenIdentity>.Failure(AuthErrors.InvalidRefreshToken());
        }
    }
}
