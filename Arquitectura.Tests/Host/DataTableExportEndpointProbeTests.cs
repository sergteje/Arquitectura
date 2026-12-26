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
            builder.UseSetting("RateLimiting:export:PermitLimit", "500");
        }
    }

    public DataTableExportEndpointProbeTests(Factory factory) => _client = factory.CreateClient();

    private static string TokenValue(int userId = 1)
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"{userId}\",\"email\":\"probe@example.com\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(TestJwtKey));
        var signature = B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)));
        return $"{header}.{payload}.{signature}";
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? json = null, int userId = 1)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenValue(userId));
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
    public async Task GetExportDownload_RequiresAuthentication()
    {
        var response = await _client.GetAsync(
            "/api/datatable/exports/11111111-1111-1111-1111-111111111111/download",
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

    [Fact]
    public async Task PostExport_ThrottlesPerUserAndReturnsRetryAfter()
    {
        using var root = new Factory();
        using var factory = root.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:export:PermitLimit", "2"));
        using var client = factory.CreateClient();
        const string path = "/api/datatable/Users/export";
        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => client.SendAsync(Request(HttpMethod.Post, path, "{}"), Token)));
        try
        {
            responses.Count(response => response.StatusCode == HttpStatusCode.NotFound).Should().Be(2);
            responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests).Should().Be(2);
            responses.Where(response => response.StatusCode == HttpStatusCode.TooManyRequests)
                .Should().OnlyContain(response => response.Headers.RetryAfter != null);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }
        using var read = await client.SendAsync(Request(HttpMethod.Get, "/api/datatable/Users/definition"), Token);
        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var auth = await client.PostAsJsonAsync("/api/auth/login", new { email = "", password = "" }, Token);
        auth.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var otherUser = await client.SendAsync(Request(HttpMethod.Post, path, "{}", userId: 2), Token);
        otherUser.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task AssertBadShapeRequest(string json, string expectedFragment)
    {
        var response = await _client.SendAsync(
            Request(HttpMethod.Post, "/api/datatable/WeatherForecasts/export", json),
            Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        body.Should().Contain("\"errors\"");
        body.Should().Contain("\"status\":400");
        body.Should().Contain(expectedFragment);
    }

    [Theory]
    [InlineData("""{"format":"pdf"}""")]
    [InlineData("""{"format":""}""")]
    [InlineData("""{"format":null}""")]
    [InlineData("""{"format":"XLSX"}""")]
    public async Task PostExport_InvalidFormat_Returns400WithoutFallingBack(string json)
    {
        await AssertBadShapeRequest(json, "Export format must be csv or xlsx");
    }

    [Fact]
    public async Task PostExport_OversizedSearch_Returns400ProblemDetailsWithErrors()
    {
        var json = "{\"page\":1,\"pageSize\":20,\"search\":\""
            + new string('a', 201)
            + "\",\"sorting\":[],\"filters\":[]}";

        await AssertBadShapeRequest(json, "Search must be at most 200 characters");
    }

    [Theory]
    [InlineData("{\"page\":1,\"pageSize\":20,\"sorting\":null,\"filters\":[]}", "Sorting cannot be null")]
    [InlineData("{\"page\":1,\"pageSize\":20,\"sorting\":[],\"filters\":null}", "Filters cannot be null")]
    public async Task PostExport_NullQueryShapeCollections_Returns400ProblemDetailsWithErrors(
        string json,
        string expectedFragment)
    {
        await AssertBadShapeRequest(json, expectedFragment);
    }

    [Fact]
    public async Task PostExport_TooManyFiltersOrSorting_Returns400ProblemDetailsWithErrors()
    {
        var filters = "[" + string.Join(",", Enumerable.Repeat(
            "{\"id\":\"Summary\",\"operator\":\"contains\",\"value\":\"x\"}",
            21)) + "]";
        var tooManyFilters = "{\"page\":1,\"pageSize\":20,\"sorting\":[],\"filters\":" + filters + "}";
        await AssertBadShapeRequest(tooManyFilters, "At most 20 filters are allowed");

        var sorting = "[" + string.Join(",", Enumerable.Repeat(
            "{\"id\":\"Date\",\"desc\":false}",
            6)) + "]";
        var tooManySorting = "{\"page\":1,\"pageSize\":20,\"sorting\":" + sorting + ",\"filters\":[]}";
        await AssertBadShapeRequest(tooManySorting, "At most 5 sort entries are allowed");
    }
}
