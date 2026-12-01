using System.Text;
using System.Text.Json;
using Arquitectura.Host.Web.Middleware;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Arquitectura.Tests.Host;

/// <summary>
/// The unhandled-exception contract: a fault the client cannot act on answers a generic detail, while
/// the exceptions the handler maps to a 4xx keep the message the API deliberately shows.
/// </summary>
public class GlobalExceptionHandlerTests
{
    private static readonly IServiceProvider Services = new ServiceCollection()
        .AddLogging()
        .AddOptions()
        .BuildServiceProvider();

    private static async Task<(int StatusCode, ProblemDetails Problem)> ExecuteAsync(Exception exception)
    {
        var handler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var context = new DefaultHttpContext { RequestServices = Services };
        var body = new MemoryStream();
        context.Response.Body = body;

        var handled = await handler.TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        handled.Should().BeTrue();
        body.Position = 0;
        using var reader = new StreamReader(body, Encoding.UTF8);
        var json = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        var problem = JsonSerializer.Deserialize<ProblemDetails>(
            json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        return (context.Response.StatusCode, problem!);
    }

    /// <summary>
    /// GIVEN an exception nobody classified, whose message carries internals such as a connection string
    /// WHEN it reaches the handler
    /// THEN the response MUST be a 500 with a fixed detail, so the internals reach the log and not the
    /// client.
    /// </summary>
    [Fact]
    public async Task UnexpectedException_ShouldHideTheMessageAndKeepFiveHundred()
    {
        var (status, problem) = await ExecuteAsync(
            new InvalidCastException("Server=localhost;User Id=sa;Password=YourStrong!Passw0rd"));

        status.Should().Be(StatusCodes.Status500InternalServerError);
        problem.Detail.Should().Be("An unexpected error occurred.");
        problem.Detail.Should().NotContain("Password");
        problem.Extensions["code"]!.ToString().Should().Be("INTERNAL_ERROR");
    }

    /// <summary>
    /// GIVEN an exception the handler maps to a client error
    /// WHEN it reaches the handler
    /// THEN the message MUST survive, because the 4xx detail is API feedback and not an internal leak.
    /// </summary>
    [Fact]
    public async Task ClientMappedException_ShouldKeepItsMessage()
    {
        var (status, problem) = await ExecuteAsync(new KeyNotFoundException("Table 'employees' not found"));

        status.Should().Be(StatusCodes.Status404NotFound);
        problem.Detail.Should().Be("Table 'employees' not found");
        problem.Extensions["code"]!.ToString().Should().Be("NOT_FOUND");
    }

    /// <summary>
    /// GIVEN a validation exception that escaped the mediator
    /// WHEN it reaches the handler
    /// THEN every failure message MUST be joined into the detail and the status MUST stay 400.
    /// </summary>
    [Fact]
    public async Task ValidationException_ShouldJoinEveryMessage()
    {
        var exception = new ValidationException(
        [
            new ValidationFailure("Email", "Email is required."),
            new ValidationFailure("Password", "Password is required.")
        ]);

        var (status, problem) = await ExecuteAsync(exception);

        status.Should().Be(StatusCodes.Status400BadRequest);
        problem.Detail.Should().Be("Email is required.; Password is required.");
        problem.Extensions["code"]!.ToString().Should().Be("BAD_REQUEST");
    }
}
