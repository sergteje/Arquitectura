using System.Text.Json;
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
            var key = reader.GetString(reader.GetOrdinal("ColumnKey"));
            columns.Add(key);
            if (key == "Id")
            {
                reader.GetBoolean(reader.GetOrdinal("IsFilterable")).Should().BeTrue();
                reader.GetString(reader.GetOrdinal("AllowedOperatorsJson")).Should().Contain("\"in\"");
                reader.GetString(reader.GetOrdinal("MetadataJson")).Should().Contain("\"selectedExportKey\":true");
            }
            if (key == "Summary")
            {
                using var metadata = JsonDocument.Parse(reader.GetString(reader.GetOrdinal("MetadataJson")));
                var options = metadata.RootElement.GetProperty("options").EnumerateArray().ToArray();
                options.Should().HaveCount(10);
                options.Single(option => option.GetProperty("value").GetString() == "Warm")
                    .GetProperty("label").GetString().Should().Be("Templado");
            }
        }
        columns.Should().Contain(["Id", "Date", "TemperatureC", "Summary"]);
    }

    [Fact(Skip = "Requires the isolated live integration services.", SkipUnless = nameof(LiveServicesEnabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task SelectedExportIdentityMigration_PreservesExistingMetadataAndIsIdempotent()
    {
        var token = TestContext.Current.CancellationToken;
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);

        SqlCommand Command(string sql)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command;
        }

        async Task<(int Version, bool Filterable, string Operators, string Metadata)> State()
        {
            await using var command = Command("""
                SELECT td.DefinitionVersion, tc.IsFilterable, tc.AllowedOperatorsJson, tc.MetadataJson
                FROM dbo.TableColumns tc INNER JOIN dbo.TableDefinitions td ON td.Id = tc.TableId
                WHERE td.TableKey = 'WeatherForecasts' AND tc.ColumnKey = 'Id'
                """);
            await using var reader = await command.ExecuteReaderAsync(token);
            Assert.True(await reader.ReadAsync(token));
            return (reader.GetInt32(0), reader.GetBoolean(1), reader.GetString(2), reader.GetString(3));
        }

        // Recreate a pre-upgrade metadata row inside a rolled-back transaction. Other live
        // tests never observe the temporary state.
        await using (var reset = Command("""
            UPDATE tc SET IsFilterable = 0, AllowedOperatorsJson = '["equals","greaterThan"]',
                MetadataJson = '{"existing":"preserve"}'
            FROM dbo.TableColumns tc INNER JOIN dbo.TableDefinitions td ON td.Id = tc.TableId
            WHERE td.TableKey = 'WeatherForecasts' AND tc.ColumnKey = 'Id'
            """))
            Assert.Equal(1, await reset.ExecuteNonQueryAsync(token));

        var before = await State();
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Arquitectura.Database")))
            root = root.Parent;
        Assert.NotNull(root);
        var scriptPath = Path.Combine(root!.FullName, "Arquitectura.Database", "Migrations", "20261226_WeatherForecast_SelectedExportIdentity.sql");
        var script = await File.ReadAllTextAsync(scriptPath, token);
        var batch = string.Join("\n", script.Split('\n').Where(line => line.Trim() != "GO"));
        await using (var migration = Command(batch))
            await migration.ExecuteNonQueryAsync(token);

        var upgraded = await State();
        upgraded.Version.Should().Be(before.Version + 1);
        upgraded.Filterable.Should().BeTrue();
        JsonSerializer.Deserialize<string[]>(upgraded.Operators).Should().Equal("equals", "greaterThan", "in");
        using (var metadata = JsonDocument.Parse(upgraded.Metadata))
        {
            metadata.RootElement.GetProperty("existing").GetString().Should().Be("preserve");
            metadata.RootElement.GetProperty("selectedExportKey").GetBoolean().Should().BeTrue();
        }

        await using (var migration = Command(batch))
            await migration.ExecuteNonQueryAsync(token);
        (await State()).Should().Be(upgraded);
        await transaction.RollbackAsync(token);
    }

    [Fact(Skip = "Requires the isolated live integration services.", SkipUnless = nameof(LiveServicesEnabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task SpanishOptionLabelsMigration_ChangesOnlyDefaultLabelsAndIsIdempotent()
    {
        var token = TestContext.Current.CancellationToken;
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);

        SqlCommand Command(string sql)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return command;
        }

        async Task<(int Version, string Metadata)> State()
        {
            await using var command = Command("""
                SELECT td.DefinitionVersion, tc.MetadataJson
                FROM dbo.TableColumns tc INNER JOIN dbo.TableDefinitions td ON td.Id = tc.TableId
                WHERE td.TableKey = 'WeatherForecasts' AND tc.ColumnKey = 'Summary'
                """);
            await using var reader = await command.ExecuteReaderAsync(token);
            Assert.True(await reader.ReadAsync(token));
            return (reader.GetInt32(0), reader.GetString(1));
        }

        await using (var reset = Command("""
            UPDATE tc SET MetadataJson = N'{"existing":"preserve","options":[{"value":"Warm","label":"Warm","extra":7},{"value":"Cool","label":"Mi etiqueta"},{"value":"Hot","label":"Hot"},{"value":"Custom","label":"Custom"}]}'
            FROM dbo.TableColumns tc INNER JOIN dbo.TableDefinitions td ON td.Id = tc.TableId
            WHERE td.TableKey = 'WeatherForecasts' AND tc.ColumnKey = 'Summary'
            """))
            Assert.Equal(1, await reset.ExecuteNonQueryAsync(token));

        var before = await State();
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Arquitectura.Database")))
            root = root.Parent;
        Assert.NotNull(root);
        var scriptPath = Path.Combine(root!.FullName, "Arquitectura.Database", "Migrations", "20261226_WeatherForecast_SpanishOptionLabels.sql");
        var script = await File.ReadAllTextAsync(scriptPath, token);
        var batch = string.Join("\n", script.Split('\n').Where(line => line.Trim() != "GO"));
        await using (var migration = Command(batch))
            await migration.ExecuteNonQueryAsync(token);

        var upgraded = await State();
        upgraded.Version.Should().Be(before.Version + 1);
        using (var metadata = JsonDocument.Parse(upgraded.Metadata))
        {
            metadata.RootElement.GetProperty("existing").GetString().Should().Be("preserve");
            var options = metadata.RootElement.GetProperty("options").EnumerateArray().ToArray();
            options.Select(option => option.GetProperty("value").GetString()).Should().Equal("Warm", "Cool", "Hot", "Custom");
            options.Select(option => option.GetProperty("label").GetString()).Should().Equal("Templado", "Mi etiqueta", "Caluroso", "Custom");
            options[0].GetProperty("extra").GetInt32().Should().Be(7);
        }

        await using (var migration = Command(batch))
            await migration.ExecuteNonQueryAsync(token);
        (await State()).Should().Be(upgraded);
        await transaction.RollbackAsync(token);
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
