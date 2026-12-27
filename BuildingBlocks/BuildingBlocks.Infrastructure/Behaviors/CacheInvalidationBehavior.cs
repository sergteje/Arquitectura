using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Extensions;

namespace BuildingBlocks.Infrastructure.Behaviors;

/// <summary>
/// Evicts the cache prefixes declared by an <see cref="ICacheInvalidatingRequest"/> after it succeeds.
/// Requests that do not declare prefixes are untouched, so one module's commands never evict another
/// module's cache entries.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type.</typeparam>
/// <param name="cache">The distributed cache.</param>
/// <param name="logger">The logger.</param>
[ResulTus.Mediator.PipelineBehavior(40)]
[ResulTus.Mediator.PipelineFilter(typeof(ICacheInvalidatingRequest))]
public sealed class CacheInvalidationBehavior<TRequest, TResponse>(
    IDistributedCacheService cache,
    ILogger<CacheInvalidationBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <inheritdoc />
    public async ValueTask<Result<TResponse, RequestError>> Handle(
        TRequest request,
        ResulTus.Mediator.RequestHandlerDelegate<TRequest, Result<TResponse, RequestError>> next,
        CancellationToken cancellationToken)
    {
        var response = await next(request, cancellationToken);

        if (request is not ICacheInvalidatingRequest invalidatingRequest)
            return response;

        // The database write already succeeded. Do not abandon invalidation merely because
        // the client disconnected after commit; the Redis command has its own timeout.
        return await ValueTask.FromResult(response).TapAsync(async (_, _) =>
        {
            foreach (var prefix in invalidatingRequest.CacheKeyPrefixes)
            {
                if (await cache.InvalidateGenerationAsync(prefix, CancellationToken.None))
                    logger.LogInformation("Cache invalidated for prefix {CachePrefix}", prefix);
                else
                    logger.LogWarning("Cache invalidation failed for prefix {CachePrefix}; existing cache entries retain their TTL", prefix);
            }
        });
    }
}
