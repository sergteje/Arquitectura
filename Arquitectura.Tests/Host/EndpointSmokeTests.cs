using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public class EndpointSmokeTests : IClassFixture<WebApplicationFactory<global::Program>>
{
    private readonly HttpClient _client;

    public EndpointSmokeTests(WebApplicationFactory<global::Program> factory)
    {
        _client = factory
            .WithWebHostBuilder(builder =>
            {
                // Disable Hangfire (and its schema bootstrap) in tests.
                builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
                builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development");
                // The host refuses to start without a signing key, and a test must not depend on the
                // developer's user secrets or on an environment variable the CI job happens to set.
                builder.UseSetting("Jwt:Key", TestJwtKey);
            })
            .CreateClient();
    }

    /// <summary>
    /// A signing key that exists only for this test suite. It is public on purpose: it never signs a
    /// token outside this process, so it protects nothing and must not be reused.
    /// </summary>
    private const string TestJwtKey = "test-signing-key-that-only-this-suite-uses-0123456789";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Alive_ReturnsOk()
    {
        var response = await _client.GetAsync("/alive", Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task OpenApiDocument_IsServed()
    {
        var response = await _client.GetAsync("/openapi/v1.json", Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync(Token);
        var normalized = content.ToLowerInvariant();
        normalized.Should().Contain("/api/auth/login");
        normalized.Should().Contain("/api/weatherforecast");
        normalized.Should().Contain("/api/organizations");
        normalized.Should().Contain("/api/organizations/{organizationid}/context");
        normalized.Should().Contain("/api/datatable/{tablekey}/definition");
    }

    [Fact]
    public async Task ScalarApiReference_IsServed()
    {
        var response = await _client.GetAsync("/scalar", Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
    }

    [Fact]
    public async Task WeatherForecast_WithoutToken_ReturnsUnauthorized()
    {
        var response = await _client.GetAsync("/api/weatherforecast", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("/api/organizations")]
    [InlineData("/api/organizations/1/context")]
    public async Task Organizations_WithoutToken_ReturnsUnauthorized(string path)
    {
        using var response = await _client.GetAsync(path, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_ReturnsRfc9457ProblemDetails()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "nobody@example.com", password = "WrongPass1!" },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var body = await response.Content.ReadAsStringAsync(Token);
        body.Should().Contain("\"status\":401");
        body.Should().Contain("\"code\"");
        body.Should().Contain("\"detail\"");
    }

    [Fact]
    public async Task Login_WithInvalidPayload_ReturnsValidationProblems()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "not-an-email", password = "" },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");

        var body = await response.Content.ReadAsStringAsync(Token);
        body.Should().Contain("\"errors\"");
        body.Should().Contain("Request.Email");
    }
}
