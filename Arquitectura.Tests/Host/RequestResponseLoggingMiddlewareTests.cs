using System.Text;
using System.Text.Json;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class RequestResponseLoggingMiddlewareTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production", "/api/weatherforecast", false, true)]
    [InlineData("Staging", "/api/weatherforecast", false, true)]
    [InlineData("Development", "/api/auth/login", false, true)]
    [InlineData("Development", "/api/auth/change-password", false, true)]
    [InlineData("Development", "/api/auth/sessions/revoke", false, true)]
    [InlineData("Development", "/api/auth/request-password-reset", false, true)]
    [InlineData("Development", "/api/auth/reset-password", false, true)]
    [InlineData("Development", "/api/auth/verify-email", false, true)]
    [InlineData("Development", "/API/AUTH/refresh", false, true)]
    [InlineData("Development", "/api/organizations/1/invitations", false, true)]
    [InlineData("Development", "/API/ORGANIZATIONS/1/invitations/accept", false, true)]
    [InlineData("Development", "/api/organizations/1/members", false, true)]
    [InlineData("Development", "/api/jobs/stats", false, true)]
    [InlineData("Development", "/api/documents/1", false, true)]
    [InlineData("Development", "/api/organizations/1/lab-requests/imports/opaque/preview", false, true)]
    [InlineData("Development", "/api/organizations/1/datatable/LabRequests/data", false, true)]
    [InlineData("Development", "/api/organizations/1/datatable/LabRequests/views", false, true)]
    [InlineData("Development", "/api/documents/1/opaque/content", false, true)]
    [InlineData("Development", "/api/machine-test", true, true)]
    [InlineData("Development", "/api/weatherforecast", false, false)]
    public async Task BodyDiagnostics_SkipSensitiveOrNonDevelopmentRequests(
        string environmentName, string path, bool machineKey, bool debugEnabled)
    {
        var marker = Guid.NewGuid().ToString("N");
        var payload = JsonSerializer.Serialize(new { arbitrary = marker });
        using var request = new MemoryStream(Encoding.UTF8.GetBytes(payload));
        using var response = new MemoryStream();
        var context = CreateContext(path, request, response, marker);
        if (machineKey)
            context.Request.Headers["X-API-Key"] = marker;
        var logger = new RecordingLogger(debugEnabled);
        var middleware = new RequestResponseLoggingMiddleware(async current =>
        {
            current.Request.Body.Should().BeSameAs(request);
            current.Response.Body.Should().BeSameAs(response);
            using var reader = new StreamReader(current.Request.Body, Encoding.UTF8, leaveOpen: true);
            Assert.True(string.Equals(await reader.ReadToEndAsync(Token), payload, StringComparison.Ordinal),
                "Request payload changed.");
            current.Response.StatusCode = StatusCodes.Status201Created;
            await current.Response.WriteAsync(payload, Token);
        }, Environment(environmentName), logger);

        await middleware.InvokeAsync(context);

        Assert.Empty(logger.Messages.Select(_ => "Unexpected body diagnostic"));
        context.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
        context.Response.Body.Should().BeSameAs(response);
        Assert.True(string.Equals(Encoding.UTF8.GetString(response.ToArray()), payload, StringComparison.Ordinal),
            "Response payload changed.");
    }

    [Fact]
    public async Task DevelopmentBodyDiagnostics_OmitsQueryAndRedactsAliasesWithoutChangingPayloads()
    {
        var queryMarker = Guid.NewGuid().ToString("N");
        var requestMarker = Guid.NewGuid().ToString("N");
        var responseMarker = Guid.NewGuid().ToString("N");
        var requestBody = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["access_token"] = requestMarker,
            ["summary"] = "ordinary request"
        });
        var responseBody = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["client-secret"] = responseMarker,
            ["message"] = "ordinary response"
        });
        using var request = new MemoryStream(Encoding.UTF8.GetBytes(requestBody));
        using var response = new MemoryStream();
        var context = CreateContext("/api/weatherforecast", request, response, queryMarker);
        var logger = new RecordingLogger(true);
        var middleware = new RequestResponseLoggingMiddleware(async current =>
        {
            using var reader = new StreamReader(current.Request.Body, Encoding.UTF8, leaveOpen: true);
            Assert.True(string.Equals(await reader.ReadToEndAsync(Token), requestBody, StringComparison.Ordinal),
                "Request payload changed.");
            current.Response.StatusCode = StatusCodes.Status201Created;
            await current.Response.WriteAsync(responseBody, Token);
        }, Environment("Development"), logger);

        await middleware.InvokeAsync(context);

        context.Response.Body.Should().BeSameAs(response);
        context.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
        Assert.True(string.Equals(Encoding.UTF8.GetString(response.ToArray()), responseBody, StringComparison.Ordinal),
            "Response payload changed.");
        logger.Messages.Should().ContainSingle();
        logger.Messages[0].Should().Contain("/api/weatherforecast").And.Contain("201")
            .And.Contain("ordinary request").And.Contain("ordinary response")
            .And.Contain(LogBodyRedactor.RedactedValue);
        Assert.False(logger.Messages[0].Contains(queryMarker, StringComparison.Ordinal)
            || logger.Messages[0].Contains("query_only", StringComparison.Ordinal), "Raw query was logged.");
        Assert.False(logger.Messages[0].Contains(requestMarker, StringComparison.Ordinal)
            || logger.Messages[0].Contains(responseMarker, StringComparison.Ordinal), "Synthetic credential marker was logged.");
    }


    [Theory]
    [InlineData("GET", "unread request fixture")]
    [InlineData("POST", "")]
    public async Task BodyDiagnostics_DoesNotReadGetOrEmptyRequestBodies(string method, string payload)
    {
        using var request = new UnreadableRequestStream(Encoding.UTF8.GetBytes(payload));
        using var response = new MemoryStream();
        var context = CreateContext("/api/weatherforecast", request, response, Guid.NewGuid().ToString("N"));
        context.Request.Method = method;
        var logger = new RecordingLogger(true);
        var middleware = new RequestResponseLoggingMiddleware(async current =>
        {
            current.Request.Body.Should().BeSameAs(request);
            current.Response.StatusCode = StatusCodes.Status201Created;
            await current.Response.WriteAsync("""{"summary":"ordinary response"}""", Token);
        }, Environment("Development"), logger);

        await middleware.InvokeAsync(context);

        context.Response.Body.Should().BeSameAs(response);
        Encoding.UTF8.GetString(response.ToArray()).Should().Be("""{"summary":"ordinary response"}""");
        logger.Messages.Should().ContainSingle().Which.Should().Contain("Request:  | Response:");
    }

    [Fact]
    public async Task BodyDiagnostics_BuffersNonSeekableRequestWithoutConsumingClientPayload()
    {
        const string payload = """{"summary":"ordinary request"}""";
        using var request = new NonSeekableRequestStream(Encoding.UTF8.GetBytes(payload));
        using var response = new MemoryStream();
        var context = CreateContext("/api/weatherforecast", request, response, Guid.NewGuid().ToString("N"));
        var logger = new RecordingLogger(true);
        var middleware = new RequestResponseLoggingMiddleware(async current =>
        {
            current.Request.Body.CanSeek.Should().BeTrue("the diagnostics must rewind the request for its consumer");
            using var reader = new StreamReader(current.Request.Body, Encoding.UTF8, leaveOpen: true);
            (await reader.ReadToEndAsync(Token)).Should().Be(payload);
            current.Response.StatusCode = StatusCodes.Status201Created;
            await current.Response.WriteAsync("""{"summary":"ordinary response"}""", Token);
        }, Environment("Development"), logger);

        await middleware.InvokeAsync(context);

        using var buffered = context.Request.Body;
        buffered.Should().NotBeSameAs(request);
        context.Response.Body.Should().BeSameAs(response);
        Encoding.UTF8.GetString(response.ToArray()).Should().Be("""{"summary":"ordinary response"}""");
        logger.Messages.Should().ContainSingle().Which.Should().Contain("ordinary request").And.Contain("ordinary response");
    }

    private sealed class UnreadableRequestStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            throw new InvalidOperationException("Request body must not be read.");
        public override int Read(Span<byte> buffer) =>
            throw new InvalidOperationException("Request body must not be read.");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromException<int>(new InvalidOperationException("Request body must not be read."));
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new InvalidOperationException("Request body must not be read."));
    }

    private sealed class NonSeekableRequestStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }

    private static DefaultHttpContext CreateContext(
        string path, MemoryStream request, MemoryStream response, string queryMarker)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = path;
        context.Request.QueryString = QueryString.Create("query_only", queryMarker);
        context.Request.Body = request;
        context.Request.ContentLength = request.Length;
        context.Response.Body = response;
        return context;
    }

    private static IHostEnvironment Environment(string environmentName)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
        return environment.Object;
    }

    private sealed class RecordingLogger(bool enabled) : ILogger<RequestResponseLoggingMiddleware>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => enabled && logLevel == LogLevel.Debug;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
