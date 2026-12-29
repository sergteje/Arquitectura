using BuildingBlocks.Abstractions.Mediator;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class RequestMarkerContractTests
{
    private sealed class DefaultCachedQuery : ICachableQuery
    {
        public string GetCacheKey() => "test:default";
        public string CacheKeyPrefix => "test";
    }

    private sealed class ShortCachedQuery : ICachableQuery
    {
        public string GetCacheKey() => "test:short";
        public string CacheKeyPrefix => "test";
        public TimeSpan CacheDuration => TimeSpan.FromSeconds(15);
    }

    [Fact]
    public void CacheDuration_DefaultsToFiveMinutesButAllowsExplicitOverride()
    {
        ICachableQuery normal = new DefaultCachedQuery();
        ICachableQuery shorter = new ShortCachedQuery();

        Assert.Equal(TimeSpan.FromMinutes(5), normal.CacheDuration);
        Assert.Equal(TimeSpan.FromSeconds(15), shorter.CacheDuration);
    }
}
