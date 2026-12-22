using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Mediator;

/// <summary>
/// The retry contract: a failure that another attempt cannot fix is answered immediately, while an
/// infrastructure failure keeps being retried.
/// </summary>
public class ResilienceBehaviorTests
{
    private sealed record ProbeRequest : IRequest<string>, IResilientRequest;

    private sealed record NonIdempotentRequest : IRequest<string>;

    /// <summary>
    /// Runs the behavior until the delegate succeeds at <paramref name="succeedAt"/> or the policy gives
    /// up, and reports how many times the pipeline ran.
    /// </summary>
    private static async Task<int> CallsAsync<TRequest>(
        TRequest request,
        Error error,
        int succeedAt = int.MaxValue)
        where TRequest : IRequest<string>
    {
        var calls = 0;
        var behavior = new ResilienceBehavior<TRequest, string>(
            NullLogger<ResilienceBehavior<TRequest, string>>.Instance);

        var result = await behavior.Handle(
            request,
            (_, _) =>
            {
                calls++;
                return ValueTask.FromResult(calls >= succeedAt
                    ? Result<string, RequestError>.Success("ok")
                    : Result<string, RequestError>.Failure(RequestError.From(error)));
            },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().Be(calls >= succeedAt, "the outcome follows the last attempt");

        return calls;
    }

    /// <summary>
    /// GIVEN a fault that another attempt cannot fix — a missing column, procedure or object, an
    /// invalid statement, or a denied grant
    /// WHEN an idempotent request fails with it
    /// THEN the pipeline MUST run once, because retrying only adds latency and noise to the log.
    /// </summary>
    [Theory]
    [InlineData("DATABASE_COLUMN_MISSING")]
    [InlineData("DATABASE_PROCEDURE_MISSING")]
    [InlineData("DATABASE_OBJECT_MISSING")]
    [InlineData("DATABASE_QUERY_INVALID")]
    [InlineData("DATABASE_PERMISSION_DENIED")]
    public async Task PermanentFault_ShouldNotBeRetried(string code)
    {
        var error = ErrorFor(code);

        var calls = await CallsAsync(new ProbeRequest(), error);

        calls.Should().Be(1, "{0} is a permanent fault", code);
    }

    /// <summary>
    /// GIVEN an infrastructure fault that a second attempt can survive — the server unavailable, a
    /// deadlock victim, a timeout, or the legacy unrecognized failure
    /// WHEN an idempotent request fails with it
    /// THEN the pipeline MUST run three times: the attempt plus two retries.
    /// </summary>
    [Theory]
    [InlineData("DATABASE_UNAVAILABLE")]
    [InlineData("DATABASE_DEADLOCK")]
    [InlineData("DATABASE_TIMEOUT")]
    [InlineData("DATABASE_ERROR")]
    public async Task TransientFault_ShouldBeRetried(string code)
    {
        var error = ErrorFor(code);

        var calls = await CallsAsync(new ProbeRequest(), error);

        calls.Should().Be(3, "{0} is worth another attempt", code);
    }

    /// <summary>
    /// GIVEN a transient fault that clears on the second attempt
    /// WHEN the pipeline retries
    /// THEN the request MUST succeed, so the retry actually rescues the work.
    /// </summary>
    [Fact]
    public async Task TransientFault_ThatClears_ShouldSucceed()
    {
        var calls = await CallsAsync(new ProbeRequest(), CommonErrors.DatabaseUnavailable(), succeedAt: 2);

        calls.Should().Be(2);
    }

    /// <summary>
    /// GIVEN a command that does not opt in to resilience
    /// WHEN it fails with a transient fault
    /// THEN it MUST run once, because retrying a write can duplicate its effect.
    /// </summary>
    [Fact]
    public async Task NonIdempotentRequest_ShouldNeverBeRetried()
    {
        var calls = await CallsAsync(new NonIdempotentRequest(), CommonErrors.DatabaseUnavailable());

        calls.Should().Be(1);
    }

    private static Error ErrorFor(string code) => code switch
    {
        "DATABASE_COLUMN_MISSING" => CommonErrors.DatabaseColumnMissing(),
        "DATABASE_PROCEDURE_MISSING" => CommonErrors.DatabaseProcedureMissing(),
        "DATABASE_OBJECT_MISSING" => CommonErrors.DatabaseObjectMissing(),
        "DATABASE_QUERY_INVALID" => CommonErrors.DatabaseQueryInvalid(),
        "DATABASE_PERMISSION_DENIED" => CommonErrors.DatabasePermissionDenied(),
        "DATABASE_UNAVAILABLE" => CommonErrors.DatabaseUnavailable(),
        "DATABASE_DEADLOCK" => CommonErrors.DatabaseDeadlock(),
        "DATABASE_TIMEOUT" => CommonErrors.DatabaseTimeout(),
        "DATABASE_ERROR" => CommonErrors.DatabaseError(),
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "unknown probe code")
    };
}
