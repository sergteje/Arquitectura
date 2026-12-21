using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Host;

public class ApiKeyMiddlewareTests
{
    private static IConfiguration Configuration(string? apiKey = "secret-key", bool requireApiKeyForHealth = false) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ApiKey:Key"] = apiKey,
                ["Health:RequireApiKey"] = requireApiKeyForHealth.ToString()
            })
            .Build();

    private static IHostEnvironment Environment(string environmentName)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
        return environment.Object;
    }

    private static async Task<(int StatusCode, bool NextCalled)> InvokeAsync(
        string path,
        string environmentName = "Production",
        string? apiKey = "secret-key",
        bool requireApiKeyForHealth = false,
        string? headerValue = null)
    {
        var nextCalled = false;
        var middleware = new ApiKeyMiddleware(
            context =>
            {
                nextCalled = true;
                context.Response.StatusCode = StatusCodes.Status200OK;
                return Task.CompletedTask;
            },
            Configuration(apiKey, requireApiKeyForHealth),
            Environment(environmentName),
            NullLogger<ApiKeyMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (headerValue is not null)
        {
            context.Request.Headers["X-API-Key"] = headerValue;
        }

        await middleware.InvokeAsync(context);
        return (context.Response.StatusCode, nextCalled);
    }

    [Fact]
    public async Task Health_IsAnonymousByDefaultInProduction()
    {
        var result = await InvokeAsync("/health");

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Health_RequiresApiKeyWhenConfigured()
    {
        var missing = await InvokeAsync("/health", requireApiKeyForHealth: true);
        missing.NextCalled.Should().BeFalse();
        missing.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var invalid = await InvokeAsync("/health", requireApiKeyForHealth: true, headerValue: "wrong");
        invalid.NextCalled.Should().BeFalse();
        invalid.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var valid = await InvokeAsync("/health", requireApiKeyForHealth: true, headerValue: "secret-key");
        valid.NextCalled.Should().BeTrue();
        valid.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Alive_StaysAnonymousWhenHealthRequiresApiKey()
    {
        var result = await InvokeAsync("/alive", requireApiKeyForHealth: true);

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Health_IsAnonymousInDevelopmentEvenWhenConfigured()
    {
        var result = await InvokeAsync(
            "/health",
            environmentName: "Development",
            requireApiKeyForHealth: true);

        result.NextCalled.Should().BeTrue();
    }
}
