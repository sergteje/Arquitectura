using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Resilience;

namespace BuildingBlocks.Infrastructure.Behaviors;

/// <summary>
/// Retries requests that explicitly opt in through <see cref="IResilientRequest"/>.
/// Non-idempotent commands must not opt in: retrying a write can duplicate its effect.
/// </summary>
/// <remarks>
/// A failed result is the normal outcome of the pipeline, so the policy inspects the result instead of
/// waiting for an exception: only infrastructure categories (<see cref="ErrorType.Failure"/>,
/// <see cref="ErrorType.Timeout"/> and <see cref="ErrorType.Unexpected"/>) are retried. A validation,
/// authentication or not-found failure short-circuits immediately.
/// <para>
/// The category alone is not enough. A database fault whose cause is the deployed schema or a missing
/// grant is permanent - <c>SqlErrorClassification.IsPermanent</c> answers that - and retrying it only
/// doubles the latency and the log noise, so it short-circuits as well. An unknown code is still
/// retried, because guessing "permanent" would hide a failure that a second attempt could survive.
/// </para>
/// </remarks>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type.</typeparam>
[ResulTus.Mediator.PipelineBehavior(30)]
public sealed class ResilienceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan BaseDelay = TimeSpan.FromMilliseconds(400);

    private readonly ILogger<ResilienceBehavior<TRequest, TResponse>> _logger;
    private readonly ResiliencePolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceBehavior{TRequest,TResponse}"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public ResilienceBehavior(ILogger<ResilienceBehavior<TRequest, TResponse>> logger)
    {
        _logger = logger;

        _policy = new ResiliencePolicyBuilder()
            .Retry(maxAttempts: MaxAttempts, baseDelay: BaseDelay, backoffFactor: 2)
            .WithTransientClassifier(error => IsTransient(RequestError.From(error)))
            .Build();
    }

    /// <inheritdoc />
    public async ValueTask<Result<TResponse, RequestError>> Handle(
        TRequest request,
        ResulTus.Mediator.RequestHandlerDelegate<TRequest, Result<TResponse, RequestError>> next,
        CancellationToken cancellationToken)
    {
        if (request is not IResilientRequest)
        {
            return await next(request, cancellationToken);
        }

        var attempt = 0;
        var result = await _policy.ExecuteAsync<TResponse, RequestError>(
            async attemptToken =>
            {
                attempt++;
                if (attempt > 1)
                {
                    _logger.LogWarning(
                        "Retry {RetryCount} for {RequestName} after a transient failure",
                        attempt - 1,
                        typeof(TRequest).Name);
                }

                return await next(request, attemptToken);
            },
            policyErrorFactory: RequestError.From,
            isRetryable: error => IsTransient(error),
            cancellationToken: cancellationToken);

        if (IsTransient(result))
        {
            _logger.LogError(
                "Retries exhausted for {RequestName} after {MaxAttempts} attempts due to {ErrorCode}",
                typeof(TRequest).Name,
                MaxAttempts,
                Describe(result));
        }

        return result;
    }

    private static bool IsTransient(RequestError requestError) =>
        requestError.Error.Type is ErrorType.Failure or ErrorType.Timeout or ErrorType.Unexpected
        && !SqlErrorClassification.IsPermanent(requestError.Error);

    private static bool IsTransient(Result<TResponse, RequestError> result) =>
        result.TryGetError(out var requestError)
        && requestError is not null
        && IsTransient(requestError);

    private static string Describe(Result<TResponse, RequestError> result) =>
        result.TryGetError(out var requestError) && requestError is not null
            ? requestError.Error.Code
            : "none";
}
