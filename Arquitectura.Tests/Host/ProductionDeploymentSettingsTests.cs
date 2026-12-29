using Arquitectura.Host.Configuration;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class ProductionDeploymentSettingsTests
{
    private static Dictionary<string, string?> SecureSettings() => new()
    {
        ["Jwt:Key"] = new string('j', 32),
        ["ApiKey:Key"] = new string('a', 32),
        ["ConnectionStrings:DefaultConnection"] = "Server=sql.example.invalid;Database=Arquitectura;User Id=app;Password=test-only;Encrypt=True;TrustServerCertificate=False",
        ["Redis:Connection"] = "redis.example.invalid:6380,ssl=true,password=test-only"
    };

    [Fact]
    public void SecureSettings_AreAccepted()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(SecureSettings()).Build();
        FluentActions.Invoking(() => ProductionDeploymentSettings.Validate(configuration)).Should().NotThrow();
    }

    [Fact]
    public void MalformedDatabaseConfigurationDoesNotEchoInput()
    {
        var values = SecureSettings();
        var marker = Guid.NewGuid().ToString("N");
        values["ConnectionStrings:DefaultConnection"] = "invalid-keyword=" + marker;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var act = () => ProductionDeploymentSettings.Validate(configuration);
        var exception = act.Should().Throw<InvalidOperationException>().Which;
        exception.Message.Should().Be("Production database or Redis configuration is invalid.");
        exception.Message.Should().NotContain(marker);
    }

    [Theory]
    [InlineData("jwt-short", "Jwt:Key", "short", "Production requires strong JWT and machine credentials.")]
    [InlineData("machine-short", "ApiKey:Key", "short", "Production requires strong JWT and machine credentials.")]
    [InlineData("sql-sa", "ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=sa;Password=test;Encrypt=True", "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("sql-trust-cert", "ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=app;Password=test;TrustServerCertificate=True", "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("sql-no-tls", "ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=app;Password=test;Encrypt=False", "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("redis-no-tls", "Redis:Connection", "redis:6379,password=test", "Production Redis requires authenticated TLS.")]
    [InlineData("redis-no-password", "Redis:Connection", "redis:6380,ssl=true", "Production Redis requires authenticated TLS.")]
    [InlineData("missing-jwt", "Jwt:Key", null, "Production requires strong JWT and machine credentials.")]
    [InlineData("missing-machine", "ApiKey:Key", null, "Production requires strong JWT and machine credentials.")]
    [InlineData("missing-sql", "ConnectionStrings:DefaultConnection", null, "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("missing-source", "ConnectionStrings:DefaultConnection", "Database=Arquitectura;User Id=app;Password=test;Encrypt=True", "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("missing-catalog", "ConnectionStrings:DefaultConnection", "Server=sql;User Id=app;Password=test;Encrypt=True", "Production SQL requires an application login and certificate-validated TLS.")]
    [InlineData("missing-user", "ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;Password=test;Encrypt=True", "Production SQL requires an application login and certificate-validated TLS.")]
    public void InsecureSettings_AreRejected(string caseName, string key, string? value, string expectedMessage)
    {
        var values = SecureSettings();
        values[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        FluentActions.Invoking(() => ProductionDeploymentSettings.Validate(configuration)).Should()
            .Throw<InvalidOperationException>("fixture {0} must fail closed", caseName).WithMessage(expectedMessage);
    }

    [Fact]
    public void JwtAndMachineCredentials_MustBeDistinct()
    {
        var values = SecureSettings();
        values["ApiKey:Key"] = values["Jwt:Key"];
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        FluentActions.Invoking(() => ProductionDeploymentSettings.Validate(configuration)).Should()
            .Throw<InvalidOperationException>().WithMessage("Production requires strong JWT and machine credentials.");
    }
}
