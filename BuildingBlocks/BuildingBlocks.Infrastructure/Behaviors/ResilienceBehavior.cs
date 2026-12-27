using BuildingBlocks.Abstractions.Mediator;
using Microsoft.Extensions.DependencyInjection;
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
[ResulTus.Mediator.PipelineFilter(typeof(IResilientRequest))]
public sealed class ResilienceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly ILogger<ResilienceBehavior<TRequest, TResponse>> _logger;
    private readonly ResiliencePolicy _policy;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResilienceBehavior{TRequest,TResponse}"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="serviceProvider">The service provider holding the request-scoped policies.</param>
    public ResilienceBehavior(
        ILogger<ResilienceBehavior<TRequest, TResponse>> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _policy = serviceProvider.GetKeyedService<ResiliencePolicy>(typeof(TRequest))
            ?? serviceProvider.GetRequiredService<ResiliencePolicy>();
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

        var result = await _policy.ExecuteAsync<TResponse, RequestError>(
            async attemptToken => await next(request, attemptToken),
            policyErrorFactory: RequestError.From,
            isRetryable: error => MediatorResiliencePolicy.IsTransient(error),
            cancellationToken: cancellationToken);

        if (IsTransient(result))
        {
            _logger.LogError(
                "Retries exhausted for {RequestName} due to {ErrorCode}",
                typeof(TRequest).Name,
                Describe(result));
        }

        return result;
    }

    private static bool IsTransient(Result<TResponse, RequestError> result) =>
        result.TryGetError(out var requestError)
        && requestError is not null
        && MediatorResiliencePolicy.IsTransient(requestError);

    private static string Describe(Result<TResponse, RequestError> result) =>
        result.TryGetError(out var requestError) && requestError is not null
            ? requestError.Error.Code
            : "none";
}
