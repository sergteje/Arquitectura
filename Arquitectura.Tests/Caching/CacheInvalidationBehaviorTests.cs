using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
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
}
