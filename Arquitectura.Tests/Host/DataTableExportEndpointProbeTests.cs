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

/// <summary>HTTP probes for the S20 export endpoint contracts.</summary>
public class DataTableExportEndpointProbeTests : IClassFixture<DataTableExportEndpointProbeTests.Factory>
{
    private const string TestJwtKey = "data-table-export-probe-signing-key-only-for-tests-0123456789";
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

    public DataTableExportEndpointProbeTests(Factory factory) => _client = factory.CreateClient();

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
    public async Task PostExport_RequiresAuthentication()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/datatable/WeatherForecasts/export",
            new { filters = new { } },
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetExportStatus_RequiresAuthentication()
    {
        var response = await _client.GetAsync(
            "/api/datatable/exports/11111111-1111-1111-1111-111111111111",
            Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostExport_UnregisteredTable_Returns404TableNotFound()
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Post, "/api/datatable/Users/export", "{}"),
            Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, body);
        body.Should().Contain("TABLE_NOT_FOUND");
    }
}
