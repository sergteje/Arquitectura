using System.Text.Json;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Infrastructure.Caching;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.Weather.Contracts;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Caching;

public class RedisCacheServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetAsync_WritesSystemTextJsonPayload()
    {
        var database = new Mock<IDatabase>();
        RedisValue captured = default;
        database.Setup(x => x.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(),
                It.IsAny<ValueCondition>(),
                It.IsAny<CommandFlags>()))
            .Callback<RedisKey, RedisValue, Expiration, ValueCondition, CommandFlags>(
                (_, value, _, _, _) => captured = value)
            .ReturnsAsync(true);
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        var service = new RedisCacheService(redis.Object, NullLogger<RedisCacheService>.Instance);
        var payload = PaginatedResponse<WeatherForecastDto>.Create(
            [
                new WeatherForecastDto
                {
                    Id = 1,
                    Date = new DateOnly(2026, 12, 21),
                    TemperatureC = 20,
                    Summary = "Cálido"
                }
            ],
            page: 1,
            pageSize: 10,
            totalCount: 1);

        await service.SetAsync("weatherforecast:all:1:10", payload, cancellationToken: Token);

        var json = captured.ToString();
        json.Should().Be(JsonSerializer.Serialize(payload));
        json.Should().Contain("\"Date\":\"2026-12-21\"");
    }

    [Fact]
    public async Task GetAsync_ReadsSystemTextJsonPayload()
    {
        var payload = new WeatherForecastDto
        {
            Id = 7,
            Date = new DateOnly(2026, 12, 21),
            TemperatureC = 22,
            Summary = "Warm"
        };
        var database = new Mock<IDatabase>();
        database.Setup(x => x.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)JsonSerializer.Serialize(payload));
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        var service = new RedisCacheService(redis.Object, NullLogger<RedisCacheService>.Instance);

        var result = await service.GetAsync<WeatherForecastDto>("weatherforecast:7", Token);

        result.Should().BeEquivalentTo(payload);
    }

    [Fact]
    public async Task GetAsync_OnCorruptPayload_ReturnsDefault()
    {
        var database = new Mock<IDatabase>();
        database.Setup(x => x.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync((RedisValue)"not json");
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        var service = new RedisCacheService(redis.Object, NullLogger<RedisCacheService>.Instance);

        var result = await service.GetAsync<WeatherForecastDto>("weatherforecast:7", Token);

        result.Should().BeNull();
    }

    [Fact]
    public async Task InvalidateGenerationAsync_OnCacheFailure_ReturnsFalse()
    {
        var database = new Mock<IDatabase>();
        database.Setup(x => x.StringSetAsync(
                It.IsAny<RedisKey>(),
                It.IsAny<RedisValue>(),
                It.IsAny<Expiration>(),
                It.IsAny<ValueCondition>(),
                It.IsAny<CommandFlags>()))
            .ThrowsAsync(new InvalidOperationException("Redis unavailable"));
        var redis = new Mock<IConnectionMultiplexer>();
        redis.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(database.Object);
        var service = new RedisCacheService(redis.Object, NullLogger<RedisCacheService>.Instance);

        Assert.False(await service.InvalidateGenerationAsync("weatherforecast", Token));
    }
}
