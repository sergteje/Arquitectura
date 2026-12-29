using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Persistence;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class InfrastructurePortOptionsTests
{
    [Fact]
    public void OptionsPreserveLocalCacheDefaultAndEmptyDatabaseConfiguration()
    {
        Assert.Equal("Redis", RedisOptions.SectionName);
        Assert.Equal("localhost:6379", new RedisOptions().Connection);
        Assert.Empty(new DatabaseOptions().ConnectionString);
    }
}
