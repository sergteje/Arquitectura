using System.Text;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Host;

public class ResultHttpResultsTests
{
    private static readonly IServiceProvider Services = new ServiceCollection()
        .AddLogging()
        .AddOptions()
        .Configure<JsonOptions>(_ => { })
        .BuildServiceProvider();

    private static async Task<(int StatusCode, string Body)> ExecuteAsync(IResult result)
    {
        var context = new DefaultHttpContext { RequestServices = Services };
        var body = new MemoryStream();
        context.Response.Body = body;

        await result.ExecuteAsync(context);

        body.Position = 0;
        using var reader = new StreamReader(body, Encoding.UTF8);
        return (context.Response.StatusCode, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("NOT_FOUND", 404)]
    [InlineData("VALIDATION_ERROR", 400)]
    [InlineData("RETRY_EXHAUSTED", 503)]
    [InlineData("JOBS_UNAVAILABLE", 503)]
    [InlineData("TIMEOUT", 504)]
    public void Map_LegacyCodes_KeepTheirStatus(string code, int expected)
    {
        ResultStatus.Map(Error.Failure(code, "boom")).Should().Be(expected);
        // A legacy code takes precedence over a contradictory typed category too.
        ResultStatus.Map(Error.Unexpected(code, "boom")).Should().Be(expected);
    }

    // Error is not xUnit-serializable. Enum/int theory data keeps each case
    // individually discoverable by MTP, including the focused mutation runner.
    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.Timeout, 504)]
    [InlineData(ErrorType.Cancelled, 499)]
    [InlineData(ErrorType.Unexpected, 500)]
    [InlineData(ErrorType.Failure, 400)]
    public void Map_ErrorTypes_MapToExpectedStatus(ErrorType type, int expected)
    {
        var error = type switch
        {
            ErrorType.Validation => Error.Validation("C", "m"),
            ErrorType.NotFound => Error.NotFound("C", "m"),
            ErrorType.Conflict => Error.Conflict("C", "m"),
            ErrorType.Unauthorized => Error.Unauthorized("C", "m"),
            ErrorType.Forbidden => Error.Forbidden("C", "m"),
            ErrorType.Timeout => Error.Timeout("C", "m"),
            ErrorType.Cancelled => Error.Cancelled("C", "m"),
            ErrorType.Unexpected => Error.Unexpected("C", "m"),
            ErrorType.Failure => Error.Failure("C", "m"),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        ResultStatus.Map(error).Should().Be(expected);
    }

    [Fact]
    public async Task ToProblemHttpResult_RendersRfc9457ProblemDetails()
    {
        var result = ResultStatus.ToProblemHttpResult(Error.NotFound("WEATHERFORECAST_NOT_FOUND", "not here"));

        var (statusCode, body) = await ExecuteAsync(result);

        statusCode.Should().Be(StatusCodes.Status404NotFound);
        body.Should().Contain("\"status\":404");
        body.Should().Contain("\"detail\":\"not here\"");
        body.Should().Contain("\"code\":\"WEATHERFORECAST_NOT_FOUND\"");
    }

    [Fact]
    public async Task ToHttpResult_OnSuccess_Returns200WithValue()
    {
        var result = ResulTus.AspNetCore.ResultHttpResultExtensions.ToHttpResult(
            Result<int>.Success(42),
            ResultStatus.Map);

        var (statusCode, body) = await ExecuteAsync(result);

        statusCode.Should().Be(StatusCodes.Status200OK);
        body.Should().Be("42");
    }

    [Fact]
    public async Task ToCreatedHttpResult_OnSuccess_Returns201WithValueAndLocation()
    {
        var result = ResultHttpResults.ToCreatedHttpResult(Result<int>.Success(7), "/api/weatherforecast/7");
        var context = new DefaultHttpContext { RequestServices = Services };
        using var body = new MemoryStream();
        context.Response.Body = body;

        await result.ExecuteAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
        context.Response.Headers.Location.ToString().Should().Be("/api/weatherforecast/7");
        Encoding.UTF8.GetString(body.ToArray()).Should().Be("7");
    }

    [Fact]
    public async Task ToAcceptedHttpResult_OnSuccess_Returns202WithValue()
    {
        var result = ResultHttpResults.ToAcceptedHttpResult(Result<int>.Success(42));

        var (statusCode, body) = await ExecuteAsync(result);

        statusCode.Should().Be(StatusCodes.Status202Accepted);
        body.Should().Be("42");
    }

    [Fact]
    public async Task ToNoContentHttpResult_OnSuccess_Returns204()
    {
        var result = ResultHttpResults.ToNoContentHttpResult(Result.Success());

        var (statusCode, body) = await ExecuteAsync(result);

        statusCode.Should().Be(StatusCodes.Status204NoContent);
        body.Should().BeEmpty();
    }

    [Fact]
    public async Task ToNoContentHttpResult_WithLegacyFailure_UsesResultStatusMap()
    {
        var result = ResultHttpResults.ToNoContentHttpResult(
            Result.Failure(Error.Failure("DATABASE_UNAVAILABLE", "boom")));

        var (statusCode, _) = await ExecuteAsync(result);

        statusCode.Should().Be(StatusCodes.Status400BadRequest);
    }
}
