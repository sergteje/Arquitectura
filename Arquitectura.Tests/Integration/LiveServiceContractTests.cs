using System.Data;
using BuildingBlocks.Infrastructure.Caching;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Contracts executed against the ephemeral SQL and Redis services in Integration CI.</summary>
public sealed class LiveServiceContractTests
{
    public static bool LiveServicesEnabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    [Fact(Skip = "Requires the isolated live integration services.", SkipUnless = nameof(LiveServicesEnabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task Sql_GetTableDefinition_ReturnsSeededMetadataAndColumns()
    {
        var token = TestContext.Current.CancellationToken;
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "dbo.sp_GetTableDefinition";
        command.Parameters.Add("@TableKey", SqlDbType.NVarChar, 100).Value = "WeatherForecasts";
        await using var reader = await command.ExecuteReaderAsync(token);

        Assert.True(await reader.ReadAsync(token));
        reader.GetString(reader.GetOrdinal("TableKey")).Should().Be("WeatherForecasts");
        reader.GetBoolean(reader.GetOrdinal("AllowExport")).Should().BeTrue();
        Assert.False(await reader.ReadAsync(token));
        Assert.True(await reader.NextResultAsync(token));

        var columns = new List<string>();
        while (await reader.ReadAsync(token))
        {
            columns.Add(reader.GetString(reader.GetOrdinal("ColumnKey")));
        }
        columns.Should().Contain(["Id", "Date", "TemperatureC", "Summary"]);
    }

    [Fact(Skip = "Requires the isolated live integration services.", SkipUnless = nameof(LiveServicesEnabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task RedisCache_RoundTripsPayloadWithExpiryAndEvictsOnlyMatchingKeys()
    {
        var token = TestContext.Current.CancellationToken;
        var endpoint = Environment.GetEnvironmentVariable("Redis__Connection");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        using var redis = await ConnectionMultiplexer.ConnectAsync(endpoint);
        var cache = new RedisCacheService(redis, NullLogger<RedisCacheService>.Instance);
        var prefix = "integration:" + Guid.NewGuid().ToString("N") + ":";
        var first = prefix + "group:first";
        var second = prefix + "group:second";
        var unrelated = prefix + "unrelated";
        try
        {
            await cache.SetAsync(first, "payload", TimeSpan.FromMinutes(2), token);
            await cache.SetAsync(second, "second", TimeSpan.FromMinutes(2), token);
            await cache.SetAsync(unrelated, "unrelated", TimeSpan.FromMinutes(2), token);
            (await cache.GetAsync<string>(first, token)).Should().Be("payload");
            (await cache.ExistsAsync(second, token)).Should().BeTrue();
            var ttl = await redis.GetDatabase().KeyTimeToLiveAsync(first);
            Assert.True(ttl is { } remaining && remaining > TimeSpan.Zero && remaining <= TimeSpan.FromMinutes(2));

            await cache.RemoveByPrefixAsync(prefix + "group:", token);
            (await cache.ExistsAsync(first, token)).Should().BeFalse();
            (await cache.ExistsAsync(second, token)).Should().BeFalse();
            (await cache.GetAsync<string>(unrelated, token)).Should().Be("unrelated");
        }
        finally
        {
            await cache.RemoveByPrefixAsync(prefix, token);
        }
    }
}
