using System.Text;
using System.Text.Json;
using Arquitectura.Host.Web.Middleware;
using BuildingBlocks.Abstractions.Notifications;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

/// <summary>
/// The unhandled-exception contract: a fault the client cannot act on answers a generic detail and keeps
/// its text in the log, while the exceptions mapped to a 4xx keep the message the API deliberately shows.
/// </summary>
public class GlobalExceptionHandlerTests
{
    private static readonly IServiceProvider Services = new ServiceCollection()
        .AddLogging()
        .AddOptions()
        .BuildServiceProvider();

    private sealed class CapturingAlertQueue : IFailureAlertQueue
    {
        public List<FailureAlert> Alerts { get; } = [];

        public void Enqueue(FailureAlert alert) => Alerts.Add(alert);
    }

    private static async Task<(int StatusCode, ProblemDetails Problem)> ExecuteAsync(
        Exception exception,
        ILogger<GlobalExceptionHandler>? logger = null,
        IFailureAlertQueue? alertQueue = null,
        HttpContext? httpContext = null,
        TimeProvider? timeProvider = null)
    {
        var handler = new GlobalExceptionHandler(
            logger ?? NullLogger<GlobalExceptionHandler>.Instance,
            timeProvider ?? new FakeTimeProvider(),
            alertQueue);
        var context = httpContext ?? new DefaultHttpContext { RequestServices = Services };
        context.RequestServices = Services;
        var body = new MemoryStream();
        context.Response.Body = body;

        var handled = await handler.TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue("the handler claims every exception it converts");
        body.Position = 0;
        using var reader = new StreamReader(body, Encoding.UTF8);
        var json = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        var problem = JsonSerializer.Deserialize<ProblemDetails>(
            json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        return (context.Response.StatusCode, problem!);
    }

    /// <summary>Keeps the entries so a test can prove what reached the log sink.</summary>
    private sealed class CapturingLogger : ILogger<GlobalExceptionHandler>
    {
        public List<(Exception? Exception, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((exception, formatter(state, exception)));
    }

    /// <summary>
    /// GIVEN an exception nobody classified, whose message carries internals such as a connection string
    /// WHEN it reaches the handler
    /// THEN the response MUST be a 500 with a fixed detail, and the exception itself MUST reach the log,
    /// so the detail lives where only the operator can read it.
    /// </summary>
    [Fact]
    public async Task UnexpectedException_ShouldHideTheMessageAndLogTheException()
    {
        var logger = new CapturingLogger();
        var exception = new InvalidCastException("Server=localhost;User Id=sa;Password=YourStrong!Passw0rd");

        var (status, problem) = await ExecuteAsync(exception, logger);

        status.Should().Be(StatusCodes.Status500InternalServerError);
        problem.Detail.Should().Be("An unexpected error occurred.");
        problem.Detail.Should().NotContain("Password");
        problem.Title.Should().Be("Internal Server Error");
        problem.Extensions["code"]!.ToString().Should().Be("INTERNAL_ERROR");
        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Exception.Should().BeSameAs(exception);
        logger.Entries[0].Message.Should().Contain("Password");
    }

    /// <summary>
    /// GIVEN every exception the handler maps to a client error
    /// WHEN it reaches the handler
    /// THEN the status, the code and the message MUST survive, because that detail is API feedback.
    /// </summary>
    [Theory]
    [InlineData("argument", StatusCodes.Status400BadRequest, "BAD_REQUEST")]
    [InlineData("argument-null", StatusCodes.Status400BadRequest, "BAD_REQUEST")]
    [InlineData("bad-http", StatusCodes.Status400BadRequest, "BAD_REQUEST")]
    [InlineData("not-found", StatusCodes.Status404NotFound, "NOT_FOUND")]
    [InlineData("unauthorized", StatusCodes.Status401Unauthorized, "UNAUTHORIZED")]
    [InlineData("conflict", StatusCodes.Status409Conflict, "CONFLICT")]
    public async Task ClientMappedException_ShouldKeepItsStatusAndMessage(
        string exceptionKind,
        int expectedStatus,
        string expectedCode)
    {
        // Discover each case independently in MTP using a serializable key;
        // construct the original exception type and message at execution.
        Exception exception = exceptionKind switch
        {
            "argument" => new ArgumentException("Name is required."),
            "argument-null" => new ArgumentNullException("email", "Email is required."),
            "bad-http" => new BadHttpRequestException("Malformed payload."),
            "not-found" => new KeyNotFoundException("Table 'employees' not found"),
            "unauthorized" => new UnauthorizedAccessException("Token expired."),
            "conflict" => new InvalidOperationException("State conflict."),
            _ => throw new ArgumentOutOfRangeException(nameof(exceptionKind))
        };
        var (status, problem) = await ExecuteAsync(exception);

        status.Should().Be(expectedStatus);
        problem.Status.Should().Be(expectedStatus);
        problem.Detail.Should().Be(exception.Message);
        problem.Extensions["code"]!.ToString().Should().Be(expectedCode);
    }

    [Fact]
    public async Task UnexpectedException_EnqueuesFailureAlertWithRequestMetadata()
    {
        var queue = new CapturingAlertQueue();
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/boom";
        context.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim("sub", "42")], "test"));
        var exception = new InvalidCastException("boom");
        var instant = new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero).AddTicks(123);
        var clock = new FakeTimeProvider(instant);

        var (status, _) = await ExecuteAsync(exception, alertQueue: queue, httpContext: context, timeProvider: clock);

        status.Should().Be(StatusCodes.Status500InternalServerError);
        queue.Alerts.Should().ContainSingle();
        var alert = queue.Alerts[0];
        alert.Code.Should().Be("INTERNAL_ERROR");
        alert.Type.Should().Be(ResulTus.ErrorType.Unexpected);
        alert.Source.Should().Be("GET /boom");
        alert.Method.Should().Be("GET");
        alert.Path.Should().Be("/boom");
        alert.UserId.Should().Be(42);
        alert.CorrelationId.Should().Be(context.TraceIdentifier);
        alert.OccurredAt.Should().Be(instant);
        alert.OccurredAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task ClientMappedException_DoesNotEnqueueFailureAlert()
    {
        var queue = new CapturingAlertQueue();

        await ExecuteAsync(new ArgumentException("bad"), alertQueue: queue);

        queue.Alerts.Should().BeEmpty();
    }
}
