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
        var logger = new RecordingLogger<RedisCacheService>();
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
