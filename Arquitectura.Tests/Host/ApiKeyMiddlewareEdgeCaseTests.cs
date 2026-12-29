using System.Text.Json;
using Microsoft.Extensions.Primitives;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Host;

public class ApiKeyMiddlewareEdgeCaseTests
{
    private static IConfiguration Configuration(
        string? apiKey = "secret-key",
        bool? requireApiKeyForHealth = null)
    {
        var values = new Dictionary<string, string?> { ["ApiKey:Key"] = apiKey };
        if (requireApiKeyForHealth is not null)
        {
            values["Health:RequireApiKey"] = requireApiKeyForHealth.Value.ToString();
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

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
        bool? requireApiKeyForHealth = null,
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
    public async Task NonExemptProductionPath_StillFailsClosed()
    {
        var missing = await InvokeAsync("/api/machine-test", requireApiKeyForHealth: true);
        missing.NextCalled.Should().BeFalse("production API paths are never exempt");
        missing.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var invalid = await InvokeAsync("/api/machine-test", requireApiKeyForHealth: true, headerValue: "wrong");
        invalid.NextCalled.Should().BeFalse();
        invalid.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var valid = await InvokeAsync("/api/machine-test", requireApiKeyForHealth: true, headerValue: "secret-key");
        valid.NextCalled.Should().BeTrue();
        valid.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task NonExemptProductionPath_WithoutConfiguredServerKey_Returns500()
    {
        var result = await InvokeAsync("/api/machine-test", apiKey: null);

        result.NextCalled.Should().BeFalse("a missing server key must fail closed");
        result.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Theory]
    [InlineData("/api/auth/login")]
    [InlineData("/api/weatherforecast")]
    [InlineData("/api/datatable")]
    [InlineData("/api/organizations")]
    [InlineData("/api/organizations/1/context")]
    public async Task BrowserEndpoints_DoNotRequireMachineCredentials(string path)
    {
        var result = await InvokeAsync(path, apiKey: null);
        result.NextCalled.Should().BeTrue("JWT authorization is enforced separately by endpoints");
    }

    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/scalar")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/hangfire")]
    [InlineData("/metrics")]
    public async Task ExistingExemptions_RemainAnonymous_WhenHealthRequiresKey(string path)
    {
        var result = await InvokeAsync(path, requireApiKeyForHealth: true);

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Health_DefaultsToAnonymous_WhenSettingAbsent()
    {
        var result = await InvokeAsync("/health", requireApiKeyForHealth: null);

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/Health")]
    [InlineData("/HEALTH")]
    [InlineData("/health/ready")]
    public async Task Health_RequiresKey_CaseInsensitivelyAndForSubpaths_WhenConfigured(string path)
    {
        var missing = await InvokeAsync(path, requireApiKeyForHealth: true);
        missing.NextCalled.Should().BeFalse();
        missing.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var invalid = await InvokeAsync(path, requireApiKeyForHealth: true, headerValue: "wrong");
        invalid.NextCalled.Should().BeFalse();
        invalid.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var valid = await InvokeAsync(path, requireApiKeyForHealth: true, headerValue: "secret-key");
        valid.NextCalled.Should().BeTrue();
        valid.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task HealthLookalikeHealthz_IsNotExempt_ByDefault()
    {
        var result = await InvokeAsync("/healthz");

        result.NextCalled.Should().BeFalse("segment matching must not exempt /healthz");
        result.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
    }

    [Theory]
    [InlineData("/alive")]
    [InlineData("/Alive")]
    [InlineData("/ALIVE")]
    public async Task Alive_StaysAnonymous_CaseInsensitively_WhenHealthRequiresKey(string path)
    {
        var result = await InvokeAsync(path, requireApiKeyForHealth: true);

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Fact]
    public async Task Development_BypassesMiddleware_ForNonExemptPath()
    {
        var result = await InvokeAsync(
            "/api/machine-test",
            environmentName: "Development",
            requireApiKeyForHealth: true);

        result.NextCalled.Should().BeTrue();
        result.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData("dedicated-valid", "jobs-fixture", "jobs-fixture", false, 200, null, null)]
    [InlineData("general-denied", "jobs-fixture", "machine-fixture", false, 403, "Invalid API Key", "The provided API key is not valid")]
    [InlineData("duplicate-denied", "jobs-fixture", "jobs-fixture", true, 403, "Invalid API Key", "The provided API key is not valid")]
    [InlineData("missing-header", "jobs-fixture", null, false, 401, "API Key not provided", "Please include 'X-API-Key' header with a valid API key")]
    [InlineData("missing-config", null, "machine-fixture", false, 500, "API Key not configured", "The server is not configured to authenticate API keys")]
    [InlineData("same-credential", "machine-fixture", "machine-fixture", false, 500, "API Key not configured", "The server is not configured to authenticate API keys")]
    public async Task ProductionJobs_RequireDedicatedCredentialAndOnlyMarkVerifiedRequests(
        string caseName, string? jobsKey, string? provided, bool duplicate, int expectedStatus,
        string? expectedError, string? expectedMessage)
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiKey:Key"] = "machine-fixture",
            ["Jobs:Api:Key"] = jobsKey
        }).Build();
        var result = await InvokeMachineAsync("/api/jobs/stats", settings, provided, duplicate);

        result.Status.Should().Be(expectedStatus, "fixture {0} must enforce the machine credential policy", caseName);
        result.NextCalled.Should().Be(expectedStatus == 200);
        if (expectedStatus == 200)
        {
            result.Verified.Should().Be(true);
            result.Body.Should().BeEmpty();
        }
        else
        {
            result.Verified.Should().BeNull();
            using var json = JsonDocument.Parse(result.Body);
            json.RootElement.GetProperty("error").GetString().Should().Be(expectedError);
            json.RootElement.GetProperty("message").GetString().Should().Be(expectedMessage);
            result.Body.Should().NotContain("jobs-fixture").And.NotContain("machine-fixture");
        }
    }

    [Theory]
    [InlineData("/api/documents/1", true, 200)]
    [InlineData("/api/documents/1", false, 401)]
    [InlineData("/api/documents2", true, 401)]
    [InlineData("/api/machine-test", true, 401)]
    public async Task DocumentExemption_RequiresEnabledExactRouteSegment(string path, bool enabled, int expectedStatus)
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApiKey:Key"] = "machine-fixture",
            ["Documents:Enabled"] = enabled.ToString()
        }).Build();
        var result = await InvokeMachineAsync(path, settings, null, false);
        result.Status.Should().Be(expectedStatus);
        result.NextCalled.Should().Be(expectedStatus == 200);
        result.Verified.Should().BeNull("an exempt request is not a verified machine credential");
    }

    private static async Task<(int Status, bool NextCalled, object? Verified, string Body)> InvokeMachineAsync(
        string path, IConfiguration settings, string? provided, bool duplicate)
    {
        var nextCalled = false;
        var middleware = new ApiKeyMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, settings, Environment("Production"), NullLogger<ApiKeyMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (provided is not null)
        {
            context.Request.Headers["X-API-Key"] = duplicate
                ? new StringValues([provided, provided]) : new StringValues(provided);
        }
        using var response = new MemoryStream();
        context.Response.Body = response;
        await middleware.InvokeAsync(context);
        context.Items.TryGetValue(ApiKeyMiddleware.MachineCredentialVerified, out var verified);
        return (context.Response.StatusCode, nextCalled, verified,
            System.Text.Encoding.UTF8.GetString(response.ToArray()));
    }
}
