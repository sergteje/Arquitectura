using System.Text;
using Microsoft.Data.SqlClient;
using StackExchange.Redis;

namespace Arquitectura.Host.Configuration;

/// <summary>Configuration checks for the production deployment profile.</summary>
public static class ProductionDeploymentSettings
{
    /// <summary>Rejects unsafe settings without echoing credential values.</summary>
    public static void Validate(IConfiguration configuration)
    {
        if (Encoding.UTF8.GetByteCount(configuration["Jwt:Key"] ?? "") < 32
            || Encoding.UTF8.GetByteCount(configuration["ApiKey:Key"] ?? "") < 32
            || string.Equals(configuration["Jwt:Key"], configuration["ApiKey:Key"], StringComparison.Ordinal))
            throw new InvalidOperationException("Production requires strong JWT and machine credentials.");

        SqlConnectionStringBuilder sql;
        ConfigurationOptions redis;
        try
        {
            sql = new SqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection") ?? "");
            redis = ConfigurationOptions.Parse(configuration["Redis:Connection"] ?? "");
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("Production database or Redis configuration is invalid.");
        }

        if (string.IsNullOrWhiteSpace(sql.DataSource)
            || string.IsNullOrWhiteSpace(sql.InitialCatalog)
            || string.IsNullOrWhiteSpace(sql.UserID)
            || string.Equals(sql.UserID.Trim(), "sa", StringComparison.OrdinalIgnoreCase)
            || sql.TrustServerCertificate || sql.Encrypt == SqlConnectionEncryptOption.Optional)
            throw new InvalidOperationException("Production SQL requires an application login and certificate-validated TLS.");

        if (!redis.Ssl || string.IsNullOrWhiteSpace(redis.Password))
            throw new InvalidOperationException("Production Redis requires authenticated TLS.");
    }
}
