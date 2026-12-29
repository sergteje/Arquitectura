using System.Runtime.CompilerServices;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Infrastructure.Caching;
using Microsoft.Extensions.Logging;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Caching;

public sealed class RedisCacheFailureBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CacheFailuresReturnNeutralResultsAndLogEachOriginalFault()
    {
        var failure = new InvalidOperationException("Fixture cache unavailable");
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(x => x.StringSetAsync((RedisKey)"write", It.IsAny<RedisValue>(), It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), CommandFlags.None))
            .ThrowsAsync(failure);
        db.Setup(x => x.KeyDeleteAsync((RedisKey)"remove", CommandFlags.None)).ThrowsAsync(failure);
        db.Setup(x => x.StringGetAsync((RedisKey)"query-generation:v2:gen", CommandFlags.None)).ThrowsAsync(failure);
        db.Setup(x => x.KeyExistsAsync((RedisKey)"exists", CommandFlags.None)).ThrowsAsync(failure);
        var redis = Multiplexer(db);
        redis.Setup(x => x.GetServers()).Throws(failure);
        var logger = new CacheLogger();
        var service = new RedisCacheService(redis.Object, logger);

        await service.SetAsync("write", 42, cancellationToken: Token);
        await service.RemoveAsync("remove", Token);
        await service.RemoveByPrefixAsync("prefix:", Token);
        Assert.Null(await service.GetGenerationAsync("gen", Token));
        Assert.False(await service.ExistsAsync("exists", Token));
        Assert.Equal(5, logger.Entries.Count);
        Assert.All(logger.Entries, entry =>
        {
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Same(failure, entry.Exception);
        });
        AssertLog(logger.Entries[0], failure, "writing cache key", "CacheKey", "write");
        AssertLog(logger.Entries[1], failure, "removing cache key", "CacheKey", "remove");
        AssertLog(logger.Entries[2], failure, "removing cache keys by prefix", "CachePrefix", "prefix:");
        AssertLog(logger.Entries[3], failure, "reading cache generation", "CachePrefix", "gen");
        AssertLog(logger.Entries[4], failure, "checking cache key", "CacheKey", "exists");
        db.VerifyAll();
        redis.VerifyAll();
    }

    [Fact]
    public async Task GenerationInitializationReturnsConcurrentWinnerAndDoesNotInventCacheToken()
    {
        const string prefix = "weather";
        const string generation = "query-generation:v2:weather";
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.SetupSequence(x => x.StringGetAsync((RedisKey)generation, CommandFlags.None))
            .ReturnsAsync(RedisValue.Null).ReturnsAsync((RedisValue)"winner");
        RedisValue candidate = default;
        ValueCondition condition = default;
        db.Setup(x => x.StringSetAsync((RedisKey)generation, It.IsAny<RedisValue>(), It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), CommandFlags.None))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>((_, value, _, when, _) =>
            {
                candidate = value;
                condition = when;
            }).ReturnsAsync(false);
        var logger = new RecordingLogger<RedisCacheService>();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);

        Assert.Equal("winner", await service.GetGenerationAsync(prefix, Token));
        Assert.True(Guid.TryParseExact(candidate.ToString(), "N", out _));
        Assert.Equal((ValueCondition)When.NotExists, condition);
        db.Verify(x => x.StringGetAsync((RedisKey)generation, CommandFlags.None), Times.Exactly(2));
        db.Verify(x => x.StringSetAsync((RedisKey)generation, It.IsAny<RedisValue>(), It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), CommandFlags.None), Times.Once);
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task PrefixRemovalSkipsReplicasAndStopsAfterDeletionFailure()
    {
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.SetupGet(x => x.Database).Returns(3);
        db.Setup(x => x.KeyDeleteAsync((RedisKey)"fixture:1", CommandFlags.None)).ReturnsAsync(true);
        var failure = new InvalidOperationException("Fixture deletion failed");
        db.Setup(x => x.KeyDeleteAsync((RedisKey)"fixture:2", CommandFlags.None)).ThrowsAsync(failure);
        var replica = new Mock<IServer>(MockBehavior.Strict);
        replica.SetupGet(x => x.IsReplica).Returns(true);
        var primary = new Mock<IServer>(MockBehavior.Strict);
        primary.SetupGet(x => x.IsReplica).Returns(false);
        primary.Setup(x => x.KeysAsync(3, (RedisValue)"fixture:*", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()))
            .Returns(Keys("fixture:1", "fixture:2", "fixture:3", Token));
        var redis = Multiplexer(db);
        redis.Setup(x => x.GetServers()).Returns([replica.Object, primary.Object]);
        var logger = new RecordingLogger<RedisCacheService>();
        var service = new RedisCacheService(redis.Object, logger);

        await service.RemoveByPrefixAsync("fixture:", Token);
        db.Verify(x => x.KeyDeleteAsync((RedisKey)"fixture:1", CommandFlags.None), Times.Once);
        db.Verify(x => x.KeyDeleteAsync((RedisKey)"fixture:2", CommandFlags.None), Times.Once);
        db.Verify(x => x.KeyDeleteAsync((RedisKey)"fixture:3", CommandFlags.None), Times.Never);
        replica.Verify(x => x.KeysAsync(It.IsAny<int>(), It.IsAny<RedisValue>(), It.IsAny<int>(), It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CommandFlags>()), Times.Never);
        primary.VerifyAll();
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Same(failure, entry.Exception);
    }

    [Fact]
    public async Task PreCancelledOperationsDoNotAccessRedisOrLog()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cts.Cancel();
        var redis = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        var logger = new RecordingLogger<RedisCacheService>();
        var service = new RedisCacheService(redis.Object, logger);
        Func<Task>[] operations =
        [
            () => service.GetAsync<string>("key", cts.Token),
            () => service.SetAsync("key", "value", cancellationToken: cts.Token),
            () => service.RemoveAsync("key", cts.Token),
            () => service.RemoveByPrefixAsync("prefix", cts.Token),
            () => service.GetGenerationAsync("prefix", cts.Token),
            () => service.InvalidateGenerationAsync("prefix", cts.Token),
            () => service.ExistsAsync("key", cts.Token)
        ];
        foreach (var operation in operations)
        {
            var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(operation);
            Assert.Equal(cts.Token, cancelled.CancellationToken);
        }
        redis.VerifyNoOtherCalls();
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task InflightCancellationPropagatesWithoutWaitingForRedisOrLoggingOutage()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var completion = new TaskCompletionSource<RedisValue>(TaskCreationOptions.RunContinuationsAsynchronously);
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(x => x.StringGetAsync((RedisKey)"pending", CommandFlags.None)).Returns(completion.Task);
        var logger = new RecordingLogger<RedisCacheService>();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);
        try
        {
            var operation = service.GetAsync<string>("pending", cts.Token);
            Assert.False(operation.IsCompleted);
            cts.Cancel();
            var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(5), Token));
            Assert.Equal(cts.Token, cancelled.CancellationToken);
            Assert.False(completion.Task.IsCompleted);
            Assert.Empty(logger.Entries);
            db.VerifyAll();
        }
        finally
        {
            completion.TrySetResult(RedisValue.Null);
        }
    }

    [Fact]
    public async Task CacheMissIsQuietButCorruptPayloadIsANeutralReadWarning()
    {
        const string missKey = "fixture:miss";
        const string corruptKey = "fixture:corrupt";
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(x => x.StringGetAsync((RedisKey)missKey, CommandFlags.None)).ReturnsAsync(RedisValue.Null);
        db.Setup(x => x.StringGetAsync((RedisKey)corruptKey, CommandFlags.None)).ReturnsAsync((RedisValue)"not json");
        var logger = new CacheLogger();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);

        Assert.Null(await service.GetAsync<string>(missKey, Token));
        Assert.Empty(logger.Entries);
        Assert.Null(await service.GetAsync<string>(corruptKey, Token));
        var entry = Assert.Single(logger.Entries);
        var exception = Assert.IsAssignableFrom<System.Text.Json.JsonException>(entry.Exception);
        AssertLog(entry, exception, "reading cache key", "CacheKey", corruptKey);
        db.VerifyAll();
        db.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, 300)]
    [InlineData(37, 37)]
    public async Task WritesHonorDefaultOrExplicitExpiration(int? requestedSeconds, int expectedSeconds)
    {
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        Expiration captured = default;
        db.Setup(x => x.StringSetAsync((RedisKey)"fixture:ttl", It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), CommandFlags.None))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>((_, _, expiry, _, _) => captured = expiry)
            .ReturnsAsync(true);
        var logger = new CacheLogger();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);
        TimeSpan? requested = requestedSeconds.HasValue ? TimeSpan.FromSeconds(requestedSeconds.Value) : null;

        await service.SetAsync("fixture:ttl", 42, expiration: requested, cancellationToken: Token);
        Assert.Equal((Expiration)TimeSpan.FromSeconds(expectedSeconds), captured);
        Assert.Empty(logger.Entries);
        db.VerifyAll();
        db.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExistingGenerationIsReadWithoutWritingANewToken()
    {
        const string key = "query-generation:v2:existing";
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(x => x.StringGetAsync((RedisKey)key, CommandFlags.None)).ReturnsAsync((RedisValue)"existing-token");
        var logger = new CacheLogger();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);
        Assert.Equal("existing-token", await service.GetGenerationAsync("existing", Token));
        Assert.Empty(logger.Entries);
        db.VerifyAll();
        db.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GenerationEvictionAfterInitializationReturnsNullWithoutInventingNamespace()
    {
        const string key = "query-generation:v2:evicted";
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.SetupSequence(x => x.StringGetAsync((RedisKey)key, CommandFlags.None))
            .ReturnsAsync(RedisValue.Null).ReturnsAsync(RedisValue.Null);
        db.Setup(x => x.StringSetAsync((RedisKey)key, It.IsAny<RedisValue>(), It.IsAny<Expiration>(),
            (ValueCondition)When.NotExists, CommandFlags.None)).ReturnsAsync(true);
        var logger = new CacheLogger();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);

        Assert.Null(await service.GetGenerationAsync("evicted", Token));
        Assert.Empty(logger.Entries);
        db.Verify(x => x.StringGetAsync((RedisKey)key, CommandFlags.None), Times.Exactly(2));
        db.Verify(x => x.StringSetAsync((RedisKey)key, It.IsAny<RedisValue>(), It.IsAny<Expiration>(),
            (ValueCondition)When.NotExists, CommandFlags.None), Times.Once);
        db.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReadAndRotationOutagesLogOnlySafeOperationContextAndReturnNeutralResults()
    {
        var failure = new InvalidOperationException("Fixture unavailable");
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(x => x.StringGetAsync((RedisKey)"fixture:read", CommandFlags.None)).ThrowsAsync(failure);
        db.Setup(x => x.StringSetAsync((RedisKey)"query-generation:v2:rotate", It.IsAny<RedisValue>(),
            It.IsAny<Expiration>(), It.IsAny<ValueCondition>(), CommandFlags.None)).ThrowsAsync(failure);
        var logger = new CacheLogger();
        var service = new RedisCacheService(Multiplexer(db).Object, logger);

        Assert.Null(await service.GetAsync<string>("fixture:read", Token));
        Assert.False(await service.InvalidateGenerationAsync("rotate", Token));
        Assert.Equal(2, logger.Entries.Count);
        AssertLog(logger.Entries[0], failure, "reading cache key", "CacheKey", "fixture:read");
        AssertLog(logger.Entries[1], failure, "rotating cache generation", "CachePrefix", "rotate");
        db.VerifyAll();
        db.VerifyNoOtherCalls();
    }

    private static void AssertLog(CacheLog entry, Exception exception, string operation, string field, string value)
    {
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Same(exception, entry.Exception);
        Assert.Contains(operation, entry.Message, StringComparison.Ordinal);
        Assert.Contains(entry.Fields, pair => pair.Key == field && Equals(pair.Value, value));
    }

    private sealed record CacheLog(LogLevel Level, Exception? Exception, string Message, KeyValuePair<string, object?>[] Fields);

    private sealed class CacheLogger : ILogger<RedisCacheService>
    {
        public List<CacheLog> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add(new CacheLog(logLevel, exception, formatter(state, exception),
                state is IEnumerable<KeyValuePair<string, object?>> fields ? fields.ToArray() : []));
    }

    private static Mock<IConnectionMultiplexer> Multiplexer(Mock<IDatabase> db)
    {
        var redis = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        redis.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(db.Object);
        return redis;
    }

    private static async IAsyncEnumerable<RedisKey> Keys(string first, string second, string third,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask;
        foreach (var key in new[] { first, second, third })
        {
            token.ThrowIfCancellationRequested();
            yield return key;
        }
    }
}
