using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Modules.Auth.Infrastructure.Auth;
using Modules.Auth.Services;
using Modules.Auth.Infrastructure.DependencyInjection;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class AccountRecoveryOptionsTests
{
    [Theory]
    [InlineData("Development", "http://localhost:5173", true)]
    [InlineData("Development", "https://frontend.example.invalid", true)]
    [InlineData("Development", "http://remote.example.invalid", false)]
    [InlineData("Development", "https://user@frontend.example.invalid", false)]
    [InlineData("Development", "https://frontend.example.invalid/?value=1", false)]
    [InlineData("Development", "https://frontend.example.invalid/#fragment", false)]
    [InlineData("Development", "https://frontend.example.invalid/subpath", false)]
    [InlineData("Production", "https://frontend.example.invalid", false)]
    public void EnabledRecovery_RequiresDevelopmentAndTrustedOrigin(string environmentName, string origin, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:AccountRecovery:Enabled"] = "true",
            ["Auth:AccountRecovery:FrontendOrigin"] = origin
        }).Build();
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
        using var provider = new ServiceCollection()
            .AddSingleton(environment.Object)
            .AddAuthModule(configuration)
            .BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AccountRecoveryOptions>>();
        if (valid) options.Value.Enabled.Should().BeTrue();
        else
        {
            Action read = () => _ = options.Value;
            read.Should().Throw<OptionsValidationException>().Which.Failures.Should().Contain(
                environmentName == "Production"
                    ? "Account recovery is enabled only in the Development environment."
                    : "Account recovery requires a trusted HTTPS or loopback frontend origin.");
        }
    }

    [Fact]
    public void JwtOptionsRejectMissingKeyAndBindStableDefaults()
    {
        var empty = new ConfigurationBuilder().Build();
        using var unconfigured = new ServiceCollection().AddAuthModule(empty).BuildServiceProvider();
        Action read = () => _ = unconfigured.GetRequiredService<IOptions<JwtOptions>>().Value;
        read.Should().Throw<OptionsValidationException>().Which.Failures.Should().Contain(
            "The 'Jwt:Key' setting is required. Provide it through configuration or the 'Jwt__Key' environment variable.");

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
        }).Build();
        using var configured = new ServiceCollection().AddAuthModule(configuration).BuildServiceProvider();
        var options = configured.GetRequiredService<IOptions<JwtOptions>>().Value;
        options.Issuer.Should().Be("Arquitectura");
        options.Audience.Should().Be("ArquitecturaClients");
        options.AccessTokenMinutes.Should().Be(30);
    }

    [Fact]
    public void RecoveryRemainsOptInAndUsesOneWorkerForBothRegistrations()
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Development");
        using var provider = new ServiceCollection().AddLogging().AddSingleton(environment.Object)
            .AddAuthModule(new ConfigurationBuilder().Build()).BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<AccountRecoveryOptions>>().Value;
        options.Enabled.Should().BeFalse();
        options.FrontendOrigin.Should().Be("http://localhost:5173");
        var worker = provider.GetRequiredService<AccountRecoveryWorker>();
        worker.Enabled.Should().BeFalse();
        provider.GetRequiredService<IAccountRecoveryRequests>().Should().BeSameAs(worker);
        provider.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeSameAs(worker);
    }

    [Fact]
    public void AuthModuleRejectsNullCompositionArguments()
    {
        var configuration = new ConfigurationBuilder().Build();
        Action missingServices = () => AuthModuleExtensions.AddAuthModule(null!, configuration);
        missingServices.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("services");
        Action missingConfiguration = () => new ServiceCollection().AddAuthModule(null!);
        missingConfiguration.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("configuration");
    }
}
