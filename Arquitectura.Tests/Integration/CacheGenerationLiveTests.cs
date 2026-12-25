using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Logging.Abstractions;
using ResulTus;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class CacheGenerationLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    private sealed record Payload(string Value);
    private sealed record Query(string CacheKeyPrefix, string Key) : ICachableQuery
    {
        public string GetCacheKey() => Key;
        public TimeSpan CacheDuration => TimeSpan.FromSeconds(30);
    }

    [Fact(Skip = "Requires disposable Redis.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task LateReaderCannotRepopulateCurrentGeneration()
    {
        var token = TestContext.Current.CancellationToken;
        var endpoint = Environment.GetEnvironmentVariable("Redis__Connection");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        using var first = await ConnectionMultiplexer.ConnectAsync(endpoint);
        using var second = await ConnectionMultiplexer.ConnectAsync(endpoint);
        var reader = new RedisCacheService(first, NullLogger<RedisCacheService>.Instance);
        var writer = new RedisCacheService(second, NullLogger<RedisCacheService>.Instance);
        var query = new Query($"integration:{Guid.NewGuid():N}", "item");
        var other = new Query($"integration:{Guid.NewGuid():N}", "item");
        var loadedOld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumeOld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = reader.GetOrSetAsync<Payload>(query, async cancellationToken =>
        {
            loadedOld.SetResult();
            await resumeOld.Task.WaitAsync(cancellationToken);
            return Result<Payload>.Success(new Payload("old"));
        }, token);
        await loadedOld.Task.WaitAsync(token);
        try
        {
            var otherSeed = await writer.GetOrSetAsync<Payload>(other,
                _ => Task.FromResult(Result<Payload>.Success(new Payload("unrelated"))), token);
            Assert.True(otherSeed.IsSuccess);
            Assert.True(await writer.InvalidateGenerationAsync(query.CacheKeyPrefix, token));
            var fresh = await writer.GetOrSetAsync<Payload>(query,
                _ => Task.FromResult(Result<Payload>.Success(new Payload("new"))), token);
            Assert.True(fresh.TryGetValue(out var freshValue));
            Assert.Equal("new", freshValue!.Value);
        }
        finally
        {
            resumeOld.TrySetResult();
            var oldResult = await stale;
            Assert.True(oldResult.TryGetValue(out var oldValue));
            Assert.Equal("old", oldValue!.Value);
        }

        var cached = await reader.GetOrSetAsync<Payload>(query,
            _ => throw new InvalidOperationException("The current generation should already contain the new value"), token);
        Assert.True(cached.TryGetValue(out var value));
        Assert.Equal("new", value!.Value);
        var untouched = await reader.GetOrSetAsync<Payload>(other,
            _ => throw new InvalidOperationException("The unrelated cache must remain populated"), token);
        Assert.True(untouched.TryGetValue(out var otherValue));
        Assert.Equal("unrelated", otherValue!.Value);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            reader.GetGenerationAsync(query.CacheKeyPrefix, cancelled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            reader.RemoveByPrefixAsync(query.CacheKeyPrefix, cancelled.Token));
    }
}
