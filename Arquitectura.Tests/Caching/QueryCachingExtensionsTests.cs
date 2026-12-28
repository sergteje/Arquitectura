using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Caching;

public class QueryCachingExtensionsTests
{
    private sealed record Payload(string Value);

    private sealed record CacheableQuery(string Key) : ICachableQuery
    {
        public string GetCacheKey() => Key;

        public string CacheKeyPrefix => "test";

        public TimeSpan CacheDuration => TimeSpan.FromMinutes(1);
    }

    private sealed class InMemoryCache : IDistributedCacheService
    {
        private readonly Dictionary<string, object> _entries = [];

        public int GetCalls { get; private set; }

        public int SetCalls { get; private set; }

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            GetCalls++;
            return Task.FromResult(_entries.TryGetValue(key, out var value) ? (T?)value : default);
        }

        public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default)
        {
            SetCalls++;
            _entries[key] = value!;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByPrefixAsync(string keyPrefix, CancellationToken cancellationToken = default)
        {
            foreach (var key in _entries.Keys.Where(key => key.StartsWith(keyPrefix, StringComparison.Ordinal)).ToList())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }

        private string _generation = "initial";

        public Task<string?> GetGenerationAsync(string keyPrefix, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(_generation);

        public Task<bool> InvalidateGenerationAsync(string keyPrefix, CancellationToken cancellationToken = default)
        {
            _generation = Guid.NewGuid().ToString("N");
            return Task.FromResult(true);
        }

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(_entries.ContainsKey(key));
    }

    [Fact]
    public async Task GetOrSetAsync_OnMiss_RunsFactoryAndCachesThePayload()
    {
        var cache = new InMemoryCache();
        var query = new CacheableQuery("k1");
        var factoryCalls = 0;

        var result = await cache.GetOrSetAsync<Payload>(
            query,
            _ =>
            {
                factoryCalls++;
                return Task.FromResult(Result<Payload>.Success(new Payload("value")));
            },
            CancellationToken.None);

        factoryCalls.Should().Be(1);
        cache.SetCalls.Should().Be(1);
        result.TryGetValue(out var payload).Should().BeTrue();
        payload!.Value.Should().Be("value");
    }

    [Fact]
    public async Task GetOrSetAsync_OnHit_DoesNotRunFactory()
    {
        var cache = new InMemoryCache();
        var query = new CacheableQuery("k2");

        await cache.SetAsync("query:v2:test:initial:k2", new Payload("cached"), cancellationToken: TestContext.Current.CancellationToken);
        var factoryCalls = 0;

        var result = await cache.GetOrSetAsync<Payload>(
            query,
            _ =>
            {
                factoryCalls++;
                return Task.FromResult(Result<Payload>.Success(new Payload("fresh")));
            },
            CancellationToken.None);

        factoryCalls.Should().Be(0);
        result.TryGetValue(out var payload).Should().BeTrue();
        payload!.Value.Should().Be("cached");
    }

    [Fact]
    public async Task GetOrSetAsync_OnFailure_DoesNotCache()
    {
        var cache = new InMemoryCache();
        var query = new CacheableQuery("k3");

        var result = await cache.GetOrSetAsync<Payload>(
            query,
            _ => Task.FromResult(Result<Payload>.Failure(Error.NotFound("MISSING", "nope"))),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        cache.SetCalls.Should().Be(0);
    }

    [Fact]
    public async Task GetOrSetAsync_NullSuccessIsNotCached()
    {
        var cache = new InMemoryCache();
        var result = await cache.GetOrSetAsync<Payload>(new CacheableQuery("null"),
            _ => Task.FromResult(Result<Payload>.Success(null!)), TestContext.Current.CancellationToken);
        result.TryGetValue(out var value).Should().BeTrue();
        value.Should().BeNull();
        cache.SetCalls.Should().Be(0);
    }

    [Fact]
    public async Task GetOrSetAsync_FailedFactoryCancellingCallerPreservesFailureAndSkipsCacheWrite()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var cache = new InMemoryCache();
        var error = Error.NotFound("MISSING", "nope");
        var result = await cache.GetOrSetAsync<Payload>(new CacheableQuery("cancelled-failure"), _ =>
        {
            caller.Cancel();
            return Task.FromResult(Result<Payload>.Failure(error));
        }, caller.Token);
        result.TryGetError(out var observed).Should().BeTrue();
        observed.Should().Be(error);
        cache.SetCalls.Should().Be(0);
    }

    [Fact]
    public async Task GetOrSetAsync_CapturedGenerationCannotOverwriteAfterInvalidation()
    {
        var cache = new InMemoryCache();
        var query = new CacheableQuery("race");
        var token = TestContext.Current.CancellationToken;
        var loadedOld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resumeOld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stale = cache.GetOrSetAsync<Payload>(query, async cancellationToken =>
        {
            loadedOld.SetResult();
            await resumeOld.Task.WaitAsync(cancellationToken);
            return Result<Payload>.Success(new Payload("old"));
        }, token);
        await loadedOld.Task.WaitAsync(token);
        try
        {
            Assert.True(await cache.InvalidateGenerationAsync(query.CacheKeyPrefix, token));
            var fresh = await cache.GetOrSetAsync<Payload>(query,
                _ => Task.FromResult(Result<Payload>.Success(new Payload("new"))), token);
            Assert.True(fresh.IsSuccess);
        }
        finally
        {
            resumeOld.TrySetResult();
            var oldResult = await stale;
            Assert.True(oldResult.IsSuccess);
        }

        var cached = await cache.GetOrSetAsync<Payload>(query,
            _ => throw new InvalidOperationException("The fresh cache entry must survive"), token);
        Assert.True(cached.TryGetValue(out var value));
        Assert.Equal("new", value!.Value);
    }

    [Fact]
    public async Task GetOrSetAsync_NullCacheRejectsBeforeInvokingFactory()
    {
        var factoryCalls = 0;
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            var result = await QueryCachingExtensions.GetOrSetAsync<Payload>(null!, new CacheableQuery("invalid"),
                _ =>
                {
                    factoryCalls++;
                    return Task.FromResult(Result<Payload>.Success(new Payload("unexpected")));
                }, TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess);
        });
        Assert.Equal("cache", error.ParamName);
        Assert.Equal(0, factoryCalls);
    }

    [Fact]
    public async Task GetOrSetAsync_NullQueryRejectsBeforeCacheOrFactory()
    {
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        var factoryCalls = 0;
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            var result = await cache.Object.GetOrSetAsync<Payload>(null!, _ =>
            {
                factoryCalls++;
                return Task.FromResult(Result<Payload>.Success(new Payload("unexpected")));
            }, TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess);
        });
        Assert.Equal("query", error.ParamName);
        Assert.Equal(0, factoryCalls);
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetOrSetAsync_NullFactoryRejectsBeforeCacheLookup()
    {
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        var error = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            var result = await cache.Object.GetOrSetAsync<Payload>(new CacheableQuery("invalid"), null!,
                TestContext.Current.CancellationToken);
            Assert.True(result.IsSuccess);
        });
        Assert.Equal("factory", error.ParamName);
        cache.VerifyNoOtherCalls();
    }
}
