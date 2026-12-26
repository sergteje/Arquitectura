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
    [InlineData("Jwt:Key", "short")]
    [InlineData("ApiKey:Key", "short")]
    [InlineData("ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=sa;Password=test;Encrypt=True")]
    [InlineData("ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=app;Password=test;TrustServerCertificate=True")]
    [InlineData("ConnectionStrings:DefaultConnection", "Server=sql;Database=Arquitectura;User Id=app;Password=test;Encrypt=False")]
    [InlineData("Redis:Connection", "redis:6379,password=test")]
    [InlineData("Redis:Connection", "redis:6380,ssl=true")]
    public void InsecureSettings_AreRejected(string key, string value)
    {
        var values = SecureSettings();
        values[key] = value;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        FluentActions.Invoking(() => ProductionDeploymentSettings.Validate(configuration)).Should().Throw<InvalidOperationException>();
    }
}
