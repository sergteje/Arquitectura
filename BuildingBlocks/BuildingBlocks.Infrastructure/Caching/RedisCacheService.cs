using System.Text.Json;
using BuildingBlocks.Abstractions.Caching;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Caching;

/// <summary>
/// Redis-backed <see cref="IDistributedCacheService"/> built directly on the shared
/// <see cref="IConnectionMultiplexer"/>. Every failure is logged and swallowed: an unavailable cache
/// never fails an underlying database operation. Cancellation is propagated; a failed invalidation
/// can leave stale values until their TTL expires.
/// </summary>
/// <param name="redis">The shared Redis multiplexer.</param>
/// <param name="logger">The logger.</param>
public sealed class RedisCacheService(
    IConnectionMultiplexer redis,
    ILogger<RedisCacheService> logger) : IDistributedCacheService
{
    private static readonly TimeSpan DefaultExpiration = TimeSpan.FromMinutes(5);

    /// <inheritdoc />
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var value = await redis.GetDatabase().StringGetAsync(key).WaitAsync(cancellationToken);

            return value.HasValue
                ? JsonSerializer.Deserialize<T>(value.ToString())
                : default;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error reading cache key {CacheKey}", key);
            return default;
        }
    }

    /// <inheritdoc />
    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var payload = JsonSerializer.Serialize(value);
            await redis.GetDatabase().StringSetAsync(key, payload, expiration ?? DefaultExpiration).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error writing cache key {CacheKey}", key);
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(key).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error removing cache key {CacheKey}", key);
        }
    }

    /// <inheritdoc />
    public async Task RemoveByPrefixAsync(string keyPrefix, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var database = redis.GetDatabase();

            foreach (var server in redis.GetServers())
            {
                if (server.IsReplica)
                {
                    continue;
                }

                await foreach (var key in server.KeysAsync(database.Database, pattern: $"{keyPrefix}*")
                    .WithCancellation(cancellationToken))
                {
                    await database.KeyDeleteAsync(key).WaitAsync(cancellationToken);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error removing cache keys by prefix {CachePrefix}", keyPrefix);
        }
    }

    private static string GenerationKey(string prefix) => $"query-generation:v2:{prefix}";

    /// <inheritdoc />
    public async Task<string?> GetGenerationAsync(string keyPrefix, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var database = redis.GetDatabase();
            var key = GenerationKey(keyPrefix);
            var current = await database.StringGetAsync(key).WaitAsync(cancellationToken);
            if (current.HasValue)
            {
                return current.ToString();
            }

            // Random tokens prevent resurrection of an old namespace after Redis eviction/reset.
            var candidate = Guid.NewGuid().ToString("N");
            await database.StringSetAsync(key, candidate, when: When.NotExists).WaitAsync(cancellationToken);
            current = await database.StringGetAsync(key).WaitAsync(cancellationToken);
            return current.HasValue ? current.ToString() : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error reading cache generation {CachePrefix}", keyPrefix);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> InvalidateGenerationAsync(string keyPrefix, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await redis.GetDatabase().StringSetAsync(GenerationKey(keyPrefix), Guid.NewGuid().ToString("N"))
                .WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error rotating cache generation {CachePrefix}", keyPrefix);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await redis.GetDatabase().KeyExistsAsync(key).WaitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Error checking cache key {CacheKey}", key);
            return false;
        }
    }
}
