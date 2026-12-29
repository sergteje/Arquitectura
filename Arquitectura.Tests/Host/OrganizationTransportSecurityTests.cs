using System.Net;
using System.Security.Claims;
using Hangfire;
using Hangfire.Dashboard;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationTransportSecurityTests
{
    [Fact]
    public async Task TrustedProxyCanForwardClientPartitionButUntrustedHeadersCannotEvadeRateLimit()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("RateLimiting:read:PermitLimit", "1");
            builder.UseSetting("RateLimiting:WindowSeconds", "600");
            builder.UseSetting("RateLimiting:TrustedProxies:0", "127.0.0.1");
        });

        // The same anonymous client must not bypass the read limiter by forging
        // forwarding headers at the organization permission boundary.
        var first = await Send("127.0.0.1", "192.0.2.10");
        first.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        first.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("192.0.2.10"));
        (await Send("127.0.0.1", "192.0.2.10")).Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        (await Send("127.0.0.1", "192.0.2.11")).Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        var forged = await Send("192.0.2.20", "192.0.2.12");
        forged.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        forged.Connection.RemoteIpAddress.Should().Be(IPAddress.Parse("192.0.2.20"));
        (await Send("192.0.2.20", "192.0.2.13")).Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);

        Task<HttpContext> Send(string transportIp, string forwardedIp) => factory.Server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = "/api/organizations/1/permissions";
            context.Connection.RemoteIpAddress = IPAddress.Parse(transportIp);
            context.Request.Headers["X-Forwarded-For"] = forwardedIp;
            context.Request.Headers["X-Forwarded-Proto"] = "https";
        }, token);
    }

    [Fact]
    public void SecureDeploymentFlagRejectsNonProductionHostBeforeOpeningServices()
    {
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Deployment:RequireSecureSettings", "true");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
        });
        FluentActions.Invoking(() => factory.CreateClient().Dispose())
            .Should().Throw<InvalidOperationException>().WithMessage("*requires the Production environment*");
    }

    [Fact]
    public void MissingSigningKeyRejectsHostRatherThanStartingAnUnprotectedApi()
    {
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", " ");
        });
        FluentActions.Invoking(() => factory.CreateClient().Dispose())
            .Should().Throw<InvalidOperationException>().WithMessage("*Jwt:Key*required*");
    }
}

public sealed class HostHttpDefenseTests
{
    [Fact]
    public async Task AlreadyStartedResponseIsNotMutatedBySecurityMiddleware()
    {
        var response = new Mock<IHttpResponseFeature>();
        response.SetupGet(x => x.HasStarted).Returns(true);
        var headers = new HeaderDictionary { ["Cache-Control"] = "no-store" };
        response.SetupGet(x => x.Headers).Returns(headers);
        var context = new DefaultHttpContext();
        context.Features.Set(response.Object);
        context.Request.Path = "/api/organizations/1/permissions";

        var called = false;
        var middleware = new SecurityHeadersMiddleware(next =>
        {
            called = true;
            return Task.CompletedTask;
        }, NullLogger<SecurityHeadersMiddleware>.Instance);
        await middleware.InvokeAsync(context);

        called.Should().BeTrue();
        headers.Should().ContainSingle();
        headers["Cache-Control"].ToString().Should().Be("no-store");
    }

    [Theory]
    [InlineData("Development", false, "127.0.0.1", true)]
    [InlineData("Development", false, "192.0.2.20", false)]
    [InlineData("Development", true, "192.0.2.20", true)]
    [InlineData("Production", true, "127.0.0.1", false)]
    [InlineData("Production", false, null, false)]
    public void MachineDashboardRemainsDevelopmentOnlyEvenWithAnAuthenticatedPrincipal(
        string environmentName, bool authenticated, string? ip, bool expected)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
        using var services = new ServiceCollection().BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Connection.RemoteIpAddress = ip is null ? null : IPAddress.Parse(ip);
        http.User = new ClaimsPrincipal(authenticated
            ? new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "fixture")
            : new ClaimsIdentity());
        var dashboard = new AspNetCoreDashboardContext(new Mock<JobStorage>().Object, new DashboardOptions(), http);
        new HangfireDashboardAuthorizationFilter(environment.Object).Authorize(dashboard).Should().Be(expected);
    }

    [Theory]
    [InlineData("/api/auth/login", true)]
    [InlineData("/api/organizations/1", true)]
    [InlineData("/api/admin", true)]
    [InlineData("/api/documents/1", true)]
    [InlineData("/api/user/profile", true)]
    [InlineData("/api/authentication", false)]
    [InlineData("/api/organizations-other", false)]
    [InlineData("/api/administrator", false)]
    [InlineData("/api/documents-public", false)]
    [InlineData("/api/user/profile-image", false)]
    [InlineData("/api/weatherforecast", false)]
    public async Task ResponseHeaders_PreserveSecurityAndOnlyDisableCachingForSensitiveSegments(string path, bool sensitive)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Headers.CacheControl = "public, max-age=60";
        var calls = 0;
        var middleware = new SecurityHeadersMiddleware(next =>
        {
            next.Should().BeSameAs(context);
            calls++;
            return Task.CompletedTask;
        }, NullLogger<SecurityHeadersMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        calls.Should().Be(1);
        var headers = context.Response.Headers;
        headers.StrictTransportSecurity.ToString().Should().Be("max-age=31536000; includeSubDomains; preload");
        headers.XContentTypeOptions.ToString().Should().Be("nosniff");
        headers.XFrameOptions.ToString().Should().Be("DENY");
        headers.XXSSProtection.ToString().Should().Be("1; mode=block");
        headers["Referrer-Policy"].ToString().Should().Be("strict-origin-when-cross-origin");
        headers.ContentSecurityPolicy.ToString().Should().Be(
            "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; "
            + "font-src 'self'; connect-src 'self'; frame-ancestors 'none';");
        headers["Permissions-Policy"].ToString().Should().Be(
            "accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()");

        if (sensitive)
        {
            headers.CacheControl.ToString().Should().Be("no-store, no-cache, must-revalidate, private");
            headers.Pragma.ToString().Should().Be("no-cache");
            headers.Expires.ToString().Should().Be("0");
        }
        else
        {
            headers.CacheControl.ToString().Should().Be("public, max-age=60");
            headers.ContainsKey("Pragma").Should().BeFalse();
            headers.ContainsKey("Expires").Should().BeFalse();
        }
    }

}
