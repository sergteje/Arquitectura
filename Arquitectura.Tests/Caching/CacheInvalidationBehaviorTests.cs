using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Caching;

public sealed class CacheInvalidationBehaviorTests
{
    private sealed record Write : IRequest<string>, ICacheInvalidatingRequest
    {
        public IReadOnlyList<string> CacheKeyPrefixes => ["weather", "lab"];
    }

    private sealed record Read : IRequest<string>;

    [Fact]
    public async Task FailedWriteAndOrdinaryReadNeverInvalidate()
    {
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        var token = TestContext.Current.CancellationToken;
        var error = Error.NotFound("MISSING", "missing");
        var failed = new CacheInvalidationBehavior<Write, string>(cache.Object,
            NullLogger<CacheInvalidationBehavior<Write, string>>.Instance);
        Assert.Equal("MISSING", (await failed.Handle(new(), (_, _) => ValueTask.FromResult(Result<string, RequestError>.Failure(RequestError.From(error))), token))
            .ShouldFail().Error.Code);
        var read = new CacheInvalidationBehavior<Read, string>(cache.Object,
            NullLogger<CacheInvalidationBehavior<Read, string>>.Instance);
        Assert.Equal("ok", (await read.Handle(new(), (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")), token)).ShouldSucceed());
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CommittedWriteStillInvalidatesEveryPrefixWhenCallerCancelsAndOneCacheFails()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.InvalidateGenerationAsync("weather", CancellationToken.None)).ReturnsAsync(false);
        cache.Setup(x => x.InvalidateGenerationAsync("lab", CancellationToken.None)).ReturnsAsync(true);
        var behavior = new CacheInvalidationBehavior<Write, string>(cache.Object,
            NullLogger<CacheInvalidationBehavior<Write, string>>.Instance);
        var result = await behavior.Handle(new(), (_, _) =>
        {
            caller.Cancel();
            return ValueTask.FromResult(Result<string, RequestError>.Success("committed"));
        }, caller.Token);
        Assert.Equal("committed", result.ShouldSucceed());
        cache.Verify(x => x.InvalidateGenerationAsync("weather", CancellationToken.None), Times.Once);
        cache.Verify(x => x.InvalidateGenerationAsync("lab", CancellationToken.None), Times.Once);
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidationLogsFailureWithRetainedTtlAndSuccessForTheCorrectPrefixes()
    {
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.InvalidateGenerationAsync("weather", CancellationToken.None)).ReturnsAsync(false);
        cache.Setup(x => x.InvalidateGenerationAsync("lab", CancellationToken.None)).ReturnsAsync(true);
        var logger = new Mock<ILogger<CacheInvalidationBehavior<Write, string>>>();
        var behavior = new CacheInvalidationBehavior<Write, string>(cache.Object, logger.Object);

        var result = await behavior.Handle(new(),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("committed")),
            TestContext.Current.CancellationToken);

        Assert.Equal("committed", result.ShouldSucceed());
        cache.Verify(x => x.InvalidateGenerationAsync("weather", CancellationToken.None), Times.Once);
        cache.Verify(x => x.InvalidateGenerationAsync("lab", CancellationToken.None), Times.Once);
        cache.VerifyNoOtherCalls();

        var events = logger.Invocations.Where(invocation => invocation.Method.Name == nameof(ILogger.Log)).ToArray();
        Assert.Collection(events,
            failed =>
            {
                Assert.Equal(LogLevel.Warning, Assert.IsType<LogLevel>(failed.Arguments[0]));
                var state = Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(failed.Arguments[2]);
                Assert.Contains(state, field => field.Key == "CachePrefix" && Equals(field.Value, "weather"));
                Assert.Contains("TTL", state.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("failed", state.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            },
            succeeded =>
            {
                Assert.Equal(LogLevel.Information, Assert.IsType<LogLevel>(succeeded.Arguments[0]));
                var state = Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(succeeded.Arguments[2]);
                Assert.Contains(state, field => field.Key == "CachePrefix" && Equals(field.Value, "lab"));
                Assert.Contains("invalidated", state.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            });
    }
}
