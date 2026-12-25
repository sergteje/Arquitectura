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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class ProductionAuthenticationBoundaryTests
{
    private const string JwtKey = "production-boundary-test-key-only-0123456789";
    private const string MachineKey = "machine-test-key-not-a-real-credential";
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
    public async Task VerifiedMachineIdentity_DoesNotCopyKeyToClaimsOrAudit()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ApiKey:Key"] = MachineKey }).Build();
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns("Production");
        var logger = new AuditLogger();
        var audit = new AuditTrailMiddleware(_ => Task.CompletedTask, logger);
        var middleware = new ApiKeyMiddleware(audit.InvokeAsync, config, environment.Object,
            NullLogger<ApiKeyMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/machine-test";
        context.Request.Headers["X-API-Key"] = MachineKey;

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.User.Claims.Should().NotContain(claim => claim.Value == MachineKey);
        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().Contain("User: machine").And.NotContain(MachineKey);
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

    private sealed class AuditLogger : ILogger<AuditTrailMiddleware>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
