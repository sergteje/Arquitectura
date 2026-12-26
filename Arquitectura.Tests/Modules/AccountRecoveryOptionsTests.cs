using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Modules.Auth.Infrastructure.Auth;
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
            read.Should().Throw<OptionsValidationException>();
        }
    }
}
