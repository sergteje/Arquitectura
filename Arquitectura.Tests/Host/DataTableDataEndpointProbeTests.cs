using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

/// <summary>Verifier HTTP probes for S11/S14/S17/S18 endpoint contracts.</summary>
public class DataTableDataEndpointProbeTests : IClassFixture<DataTableDataEndpointProbeTests.Factory>
{
    private const string TestJwtKey = "data-table-probe-signing-key-only-for-tests-0123456789";
    private readonly HttpClient _client;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public sealed class Factory : WebApplicationFactory<global::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development");
            builder.UseSetting("Jwt:Key", TestJwtKey);
        }
    }

    public DataTableDataEndpointProbeTests(Factory factory) => _client = factory.CreateClient();

    private static string TokenValue()
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"1\",\"email\":\"probe@example.com\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestJwtKey));
        var signature = B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)));
        return $"{header}.{payload}.{signature}";
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? json = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenValue());
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return request;
    }

    [Fact]
    public async Task PostData_RequiresAuthentication()
    {
        var response = await _client.PostAsJsonAsync("/api/datatable/WeatherForecasts/data", new { page = 1, pageSize = 20 }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LegacyGetData_RequiresAuthentication()
    {
        var response = await _client.GetAsync("/api/datatable/WeatherForecasts/data", Token);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostData_UnregisteredTable_Returns404TableNotFound()
    {
        var response = await _client.SendAsync(Request(HttpMethod.Post, "/api/datatable/Users/data", "{\"page\":1,\"pageSize\":20}"), Token);
        var body = await response.Content.ReadAsStringAsync(Token);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound, body);
        body.Should().Contain("TABLE_NOT_FOUND");
    }

    [Fact]
    public async Task LegacyGetData_UnregisteredTable_Returns404TableNotFound()
    {
        var response = await _client.SendAsync(Request(HttpMethod.Get, "/api/datatable/Users/data?page=1&pageSize=20"), Token);
        var body = await response.Content.ReadAsStringAsync(Token);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound, body);
        body.Should().Contain("TABLE_NOT_FOUND");
    }

    [Theory]
    [InlineData("{\"page\":0,\"pageSize\":20}")]
    [InlineData("{\"page\":1,\"pageSize\":0}")]
    [InlineData("{\"page\":1,\"pageSize\":20,\"sorting\":null}")]
    [InlineData("{\"page\":1,\"pageSize\":20,\"filters\":null}")]
    [InlineData("{\"page\":1,\"pageSize\":20,\"sorting\":[null]}")]
    [InlineData("{\"page\":1,\"pageSize\":20,\"filters\":[null]}")]
    public async Task PostData_InvalidShape_Returns400ProblemDetailsWithErrors(string json)
    {
        var response = await _client.SendAsync(Request(HttpMethod.Post, "/api/datatable/WeatherForecasts/data", json), Token);
        var body = await response.Content.ReadAsStringAsync(Token);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        body.Should().Contain("\"errors\"");
        body.Should().Contain("\"status\":400");
    }
}
