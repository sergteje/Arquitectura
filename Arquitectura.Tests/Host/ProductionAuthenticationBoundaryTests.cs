using System.Security.Claims;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using System.Security.Cryptography;
using System.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static Arquitectura.Tests.Host.ProductionAuthenticationBoundaryTests;

namespace Arquitectura.Tests.Host;

public sealed class ProductionAuthenticationBoundaryTests
{
    private const string JwtKey = "production-boundary-test-key-only-0123456789";
    internal const string MachineKey = "machine-test-key-not-a-real-credential";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Production_BrowserRequestsDoNotNeedMachineKey()
    {
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", JwtKey);
            builder.UseSetting("ApiKey:Key", MachineKey);
        });
        using var client = factory.CreateClient();

        // Invalid login reaches the contract validator rather than a machine-key challenge.
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email = "", password = "" }, Token);
        login.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        const string path = "/api/datatable/Users/export";
        using var anonymous = await client.PostAsJsonAsync(path, new { }, Token);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(new { })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        using var authenticated = await client.SendAsync(request, Token);
        authenticated.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await authenticated.Content.ReadAsStringAsync(Token)).Should().Contain("TABLE_NOT_FOUND");
    }

    [Fact]
    public async Task RejectedRequests_AreCorrelatedAndAuditedWithoutCredentials()
    {
        var audit = new AuditLogger();
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", JwtKey);
            builder.UseSetting("ApiKey:Key", MachineKey);
            builder.UseSetting("Jobs:Api:Enabled", "true");
            builder.UseSetting("Jobs:Api:Key", "separate-jobs-test-credential");
            builder.UseSetting("RateLimiting:export:PermitLimit", "1");
            builder.ConfigureTestServices(services =>
                services.AddSingleton<ILogger<AuditTrailMiddleware>>(audit));
        });
        using var client = factory.CreateClient();

        var bearer = CreateToken();
        using var unauthorized = new HttpRequestMessage(HttpMethod.Get,
            "/api/weatherforecast?token=query-test-marker");
        unauthorized.Headers.Add("Authorization", "Bearer invalid-bearer-test-marker");
        await AssertAuditedAsync(unauthorized, HttpStatusCode.Unauthorized, "anonymous");

        using var forbidden = new HttpRequestMessage(HttpMethod.Get,
            "/api/jobs/stats?token=query-test-marker");
        forbidden.Headers.Add("X-API-Key", "invalid-machine-test-marker");
        await AssertAuditedAsync(forbidden, HttpStatusCode.Forbidden, "anonymous");

        using var first = Export();
        await AssertAuditedAsync(first, HttpStatusCode.NotFound, "1");
        using var rejected = Export();
        await AssertAuditedAsync(rejected, HttpStatusCode.TooManyRequests, "1");

        HttpRequestMessage Export()
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                "/api/datatable/Users/export?token=query-test-marker")
            {
                Content = JsonContent.Create(new { marker = "body-test-marker" })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            return request;
        }

        async Task AssertAuditedAsync(HttpRequestMessage request, HttpStatusCode status, string identity)
        {
            var correlation = Guid.NewGuid().ToString();
            request.Headers.Add("X-Correlation-Id", correlation);
            var prior = audit.Messages.Count;
            using var response = await client.SendAsync(request, Token);
            response.StatusCode.Should().Be(status);
            response.Headers.GetValues("X-Correlation-Id").Should().ContainSingle().Which.Should().Be(correlation);
            audit.Messages.Should().HaveCount(prior + 1);
            audit.Messages[^1].Should().Contain($"-> {(int)status}").And.Contain($"User: {identity}")
                .And.Contain($"Correlation: {correlation}")
                .And.NotContain("query-test-marker").And.NotContain("invalid-machine-test-marker")
                .And.NotContain("invalid-bearer-test-marker").And.NotContain("body-test-marker")
                .And.NotContain(bearer);
        }
    }

    private static string CreateToken()
    {
        static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var payload = B64(Encoding.UTF8.GetBytes($"{{\"sub\":\"1\",\"exp\":{exp},\"iss\":\"Arquitectura\",\"aud\":\"ArquitecturaClients\"}}"));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(JwtKey));
        return $"{header}.{payload}.{B64(hmac.ComputeHash(Encoding.UTF8.GetBytes(header + "." + payload)))}";
    }

    internal sealed class AuditLogger : ILogger<AuditTrailMiddleware>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}

public sealed class HostAuditBoundaryTests
{
    [Fact]
    public async Task VerifiedMachineIdentity_DoesNotCopyKeyToClaimsOrAudit()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ApiKey:Key"] = MachineKey }).Build();
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Production");
        var logger = new AuditLogger();
        var middleware = new ApiKeyMiddleware(_ => Task.CompletedTask, config, environment.Object,
            NullLogger<ApiKeyMiddleware>.Instance);
        var audit = new AuditTrailMiddleware(middleware.InvokeAsync, logger);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/machine-test";
        context.Request.Headers["X-API-Key"] = MachineKey;

        await audit.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.User.Claims.Should().NotContain(claim => claim.Value == MachineKey);
        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().Contain("User: machine").And.NotContain(MachineKey);
    }

    [Theory]
    [InlineData(399, LogLevel.Information)]
    [InlineData(400, LogLevel.Warning)]
    [InlineData(500, LogLevel.Error)]
    public async Task AuditUsesRouteTemplateAndStructuredStatusWithoutRequestSecrets(int status, LogLevel expectedLevel)
    {
        const string marker = "synthetic-private-marker";
        const string route = "/api/organizations/{orgId}/requests/{requestId}";
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-trace" };
        context.Request.Method = HttpMethods.Put;
        context.Request.Path = "/api/organizations/1/requests/" + marker;
        context.Request.QueryString = new QueryString("?token=" + marker);
        context.Request.Headers.Authorization = "Bearer " + marker;
        context.Request.Headers["X-API-Key"] = marker;
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.42");
        context.Items["CorrelationId"] = "fixture-correlation";
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse(route),
            0, EndpointMetadataCollection.Empty, "fixture"));
        var logger = new StructuredAuditLogger();
        var calls = 0;
        var middleware = new AuditTrailMiddleware(next =>
        {
            next.Should().BeSameAs(context);
            calls++;
            next.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "42")], "fixture"));
            next.Response.StatusCode = status;
            return Task.CompletedTask;
        }, logger);

        await middleware.InvokeAsync(context);

        calls.Should().Be(1);
        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(expectedLevel);
        entry.Fields["Method"].Should().Be(HttpMethods.Put);
        entry.Fields["Path"].Should().Be(route);
        entry.Fields["StatusCode"].Should().Be(status);
        ((long)entry.Fields["DurationMs"]!).Should().BeGreaterThanOrEqualTo(0);
        entry.Fields["UserId"].Should().Be("42");
        entry.Fields["ClientIp"].Should().Be("192.0.2.42");
        entry.Fields["CorrelationId"].Should().Be("fixture-correlation");
        entry.Text.Should().NotContain(marker);
        entry.Fields.Values.Should().NotContain(value => value != null && value.ToString()!.Contains(marker));
    }

    [Theory]
    [InlineData(true, "42", null, "42")]
    [InlineData(true, null, "43", "43")]
    [InlineData(true, "42", "43", "42")]
    [InlineData(false, "42", "43", "anonymous")]
    public async Task AuditIdentityUsesAuthenticatedClaimsWithNameIdentifierPrecedenceAndTraceFallback(
        bool authenticated, string? nameIdentifier, string? subject, string expectedIdentity)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "fixture-trace" };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/api/unmatched/synthetic-private-path";
        var claims = new List<Claim>();
        if (nameIdentifier is not null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, nameIdentifier));
        if (subject is not null)
            claims.Add(new Claim("sub", subject));
        var logger = new StructuredAuditLogger();
        var middleware = new AuditTrailMiddleware(next =>
        {
            next.User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "fixture" : null));
            return Task.CompletedTask;
        }, logger);

        await middleware.InvokeAsync(context);

        var fields = logger.Entries.Should().ContainSingle().Subject.Fields;
        fields["UserId"].Should().Be(expectedIdentity);
        fields["Path"].Should().Be("(unmatched)");
        fields["CorrelationId"].Should().Be("fixture-trace");
        fields["ClientIp"].Should().BeNull();
    }

    [Theory]
    [InlineData("/health/live", true)]
    [InlineData("/alive", true)]
    [InlineData("/swagger/index.html", true)]
    [InlineData("/scalar/v1", true)]
    [InlineData("/openapi/v1.json", true)]
    [InlineData("/hangfire/jobs", true)]
    [InlineData("/metrics", true)]
    [InlineData("/health-check", false)]
    [InlineData("/metrics-extra", false)]
    public async Task AuditSkipsOnlyInfrastructureSegmentsAndAlwaysCallsNext(string path, bool skip)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var logger = new StructuredAuditLogger();
        var calls = 0;
        var middleware = new AuditTrailMiddleware(_ =>
        {
            calls++;
            return Task.CompletedTask;
        }, logger);

        await middleware.InvokeAsync(context);

        calls.Should().Be(1);
        logger.Entries.Should().HaveCount(skip ? 0 : 1);
    }

    [Fact]
    public async Task AuditRecordsDownstreamFailureWithoutSwallowingIt()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/fixture";
        var logger = new StructuredAuditLogger();
        var failure = new InvalidOperationException("fixture failure");
        var calls = 0;
        var middleware = new AuditTrailMiddleware(next =>
        {
            calls++;
            next.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return Task.FromException(failure);
        }, logger);

        var caught = await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        caught.Should().BeSameAs(failure);
        calls.Should().Be(1);
        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Fields["StatusCode"].Should().Be(StatusCodes.Status500InternalServerError);
    }

    private sealed record AuditLog(LogLevel Level, string Text, IReadOnlyDictionary<string, object?> Fields);

    private sealed class StructuredAuditLogger : ILogger<AuditTrailMiddleware>
    {
        public List<AuditLog> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var fields = state is IEnumerable<KeyValuePair<string, object?>> values
                ? values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal)
                : new Dictionary<string, object?>(StringComparer.Ordinal);
            Entries.Add(new AuditLog(logLevel, formatter(state, exception), fields));
        }
    }

}
