using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using ResulTus;
using ResulTus.Extensions;

namespace BuildingBlocks.Abstractions.Caching;

/// <summary>
/// Read-through caching for query handlers.
/// </summary>
/// <remarks>
/// Caching is explicit rather than a pipeline behavior because <see cref="Result{T}"/> is a readonly
/// struct without public setters and therefore does not round-trip through a serializer. Only the
/// successful payload is cached, which is also the only part worth caching. Generation rotation is
/// best-effort: if Redis is unavailable during a successful write, existing entries can remain stale
/// until their original TTL expires. The committed database write is not reported as failed.
/// </remarks>
public static class QueryCachingExtensions
{
    /// <summary>
    /// Returns the cached payload for <paramref name="query"/>, or runs <paramref name="factory"/> and
    /// caches its successful payload.
    /// </summary>
    /// <typeparam name="T">The cached payload type.</typeparam>
    /// <param name="cache">The distributed cache.</param>
    /// <param name="query">The query that owns the cache key and duration.</param>
    /// <param name="factory">The handler logic that produces the payload.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The cached or freshly produced result.</returns>
    public static async Task<Result<T>> GetOrSetAsync<T>(
        this IDistributedCacheService cache,
        ICachableQuery query,
        Func<CancellationToken, Task<Result<T>>> factory,
        CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(factory);

        // Capture the namespace before loading data. A concurrent write can rotate it,
        // but the late reader can only populate its original, now unreachable generation.
        var generation = await cache.GetGenerationAsync(query.CacheKeyPrefix, cancellationToken);
        if (generation is null)
        {
            return await factory(cancellationToken);
        }

        var cacheKey = $"query:v2:{query.CacheKeyPrefix}:{generation}:{query.GetCacheKey()}";

        var cached = await cache.GetAsync<T>(cacheKey, cancellationToken);
        if (cached is not null)
        {
            return Result<T>.Success(cached);
        }

        // A failed factory outcome must remain a failure even if its caller cancels concurrently.
        // Observe the caller token in the cache operation itself, as before.
        return await factory(cancellationToken).TapAsync(async (value, _) =>
        {
            if (value is not null)
                await cache.SetAsync(cacheKey, value, query.CacheDuration, cancellationToken);
        });
    }
}
