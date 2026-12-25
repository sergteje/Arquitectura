using System.Data;
using Microsoft.Data.SqlClient;
using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class GridBenchmarkContractTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_GRID_BENCHMARK") == "1";

    private static int RowCount => int.Parse(
        Environment.GetEnvironmentVariable("GRID_BENCHMARK_ROWS") ?? "100000",
        System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<SqlConnection> ConnectAsync(CancellationToken token)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        return connection;
    }

    private static SqlCommand Query(SqlConnection connection, int page, int pageSize, string? groups = null,
        string? filters = null, string? groupPath = null, string? search = null)
    {
        var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "dbo.sp_WeatherForecast_GridData";
        command.Parameters.Add("@Page", SqlDbType.Int).Value = page;
        command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;
        command.Parameters.Add("@SortingJson", SqlDbType.NVarChar, -1).Value = "[{\"id\":\"TemperatureC\",\"desc\":false}]";
        if (groups is not null) command.Parameters.Add("@GroupByJson", SqlDbType.NVarChar, -1).Value = groups;
        if (filters is not null) command.Parameters.Add("@FiltersJson", SqlDbType.NVarChar, -1).Value = filters;
        if (groupPath is not null) command.Parameters.Add("@GroupPathJson", SqlDbType.NVarChar, -1).Value = groupPath;
        if (search is not null) command.Parameters.Add("@Search", SqlDbType.NVarChar, 200).Value = search;
        return command;
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task TiedSortPages_AreStableAndDoNotOverlap()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);
        async Task<List<int>> ReadPage(int page)
        {
            await using var command = Query(connection, page, 100);
            await using var reader = await command.ExecuteReaderAsync(token);
            var ids = new List<int>();
            while (await reader.ReadAsync(token)) ids.Add(reader.GetInt32(reader.GetOrdinal("Id")));
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(RowCount);
            return ids;
        }

        var first = await ReadPage(1);
        var second = await ReadPage(2);
        first.Should().HaveCount(100).And.BeInAscendingOrder();
        second.Should().HaveCount(100).And.BeInAscendingOrder();
        first.Intersect(second).Should().BeEmpty();
        first.Should().Equal(await ReadPage(1));
        (await ReadPage(RowCount / 100 - 9)).Should().HaveCount(100);
        (await ReadPage(int.MaxValue)).Should().BeEmpty();
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task GroupedPage_PreservesTopGroupCountsAndRejectsOversizedDescendants()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);
        await using (var command = Query(connection, 1, 2, "[\"TemperatureC\",\"Summary\"]"))
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            var topRows = 0;
            var descendantRows = 0;
            while (await reader.ReadAsync(token))
            {
                if (reader.GetInt32(reader.GetOrdinal("__level")) == 0) topRows++;
                else descendantRows++;
            }
            topRows.Should().Be(2);
            descendantRows.Should().BePositive();
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(25);
        }

        await using (var command = Query(connection, 1, 1, "[\"CreatedBy\",\"Id\"]", "[{\"id\":\"Id\",\"operator\":\"lessthanorequal\",\"value\":20000}]"))
        {
            var failure = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) { }
            });
            failure.Number.Should().Be(50003);
            failure.Message.Should().Contain("10000 rows");
        }
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task FilteredMultiLevelPage_MatchesCountsAndNullGroups()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);

        await using var expected = connection.CreateCommand();
        expected.CommandText = """
            SELECT COUNT(*), COUNT(DISTINCT CAST([Date] AS date))
            FROM dbo.WeatherForecasts
            WHERE Summary IS NULL AND TemperatureC = 0;
            SELECT COUNT(*) FROM (
                SELECT DISTINCT Summary FROM dbo.WeatherForecasts WHERE TemperatureC = 0
            ) AS topGroups;
            """;
        int expectedRows, expectedChildren, expectedTotal;
        await using (var reader = await expected.ExecuteReaderAsync(token))
        {
            Assert.True(await reader.ReadAsync(token));
            expectedRows = reader.GetInt32(0);
            expectedChildren = reader.GetInt32(1);
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            expectedTotal = reader.GetInt32(0);
        }

        await using (var command = Query(connection, 1, 1, "[\"Summary\",\"Date\"]",
                         "[{\"id\":\"TemperatureC\",\"operator\":\"equals\",\"value\":0}]"))
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            var topRows = 0;
            var descendantRows = 0;
            var descendantCount = 0;
            while (await reader.ReadAsync(token))
            {
                Assert.True(reader.IsDBNull(reader.GetOrdinal("Summary")));
                if (reader.GetInt32(reader.GetOrdinal("__level")) == 0)
                {
                    topRows++;
                    reader.GetInt32(reader.GetOrdinal("__count")).Should().Be(expectedRows);
                }
                else
                {
                    descendantRows++;
                    descendantCount += reader.GetInt32(reader.GetOrdinal("__count"));
                    Assert.False(reader.IsDBNull(reader.GetOrdinal("Date")));
                }
            }

            topRows.Should().Be(1);
            descendantRows.Should().Be(expectedChildren);
            descendantCount.Should().Be(expectedRows);
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(expectedTotal);
        }

        await using (var command = Query(connection, int.MaxValue, 100, "[\"Summary\",\"Date\"]"))
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            Assert.False(await reader.ReadAsync(token));
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            // 100 of the 10,000 synthetic summary keys are replaced with a single NULL key.
            reader.GetInt32(0).Should().Be(9901);
        }
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task NullKeysAtMultipleLevels_AreParentFirstAndStable()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);
        async Task<List<int>> ReadLevels()
        {
            await using var command = Query(connection, 1, 2, """["TemperatureC","UpdatedAt","UpdatedBy"]""");
            await using var reader = await command.ExecuteReaderAsync(token);
            var levels = new List<int>();
            while (await reader.ReadAsync(token))
            {
                levels.Add(reader.GetInt32(reader.GetOrdinal("__level")));
                reader.IsDBNull(reader.GetOrdinal("UpdatedAt")).Should().BeTrue();
                reader.IsDBNull(reader.GetOrdinal("UpdatedBy")).Should().BeTrue();
            }

            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(25);
            return levels;
        }

        (await ReadLevels()).Should().Equal(0, 1, 2, 0, 1, 2);
        (await ReadLevels()).Should().Equal(0, 1, 2, 0, 1, 2);
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task GroupDetail_UsesExactKeysAndLiteralFilterAndSearchText()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);
        await using var transaction = await connection.BeginTransactionAsync(token);
        await using (var seed = connection.CreateCommand())
        {
            seed.Transaction = (SqlTransaction)transaction;
            seed.CommandText = """
                INSERT dbo.WeatherForecasts ([Date], TemperatureC, Summary, CreatedBy, UpdatedAt)
                VALUES ('20261225', 50, NULL, 'benchmark-drilldown', '2026-12-25T10:00:00'),
                       ('20261225', 50, N'', 'benchmark-drilldown', '2026-12-25T20:00:00'),
                       ('20261225', 50, N'prefix%_[suffix]', 'benchmark-drilldown', '2026-12-25T10:00:00'),
                       ('20261225', 50, N'prefixXXsuffix', 'benchmark-drilldown', '2026-12-25T10:00:00');
                """;
            await seed.ExecuteNonQueryAsync(token);
        }

        const string group = """[{"id":"CreatedBy","value":"benchmark-drilldown"}]""";
        var twentyRules = Enumerable.Range(0, 20).Select(_ => new { id = "TemperatureC", @operator = "equals", value = 50 });
        var program = new List<int> { 0 };
        for (var i = 1; i < 20; i++) program.AddRange([i, -1]);
        var filterProgram = System.Text.Json.JsonSerializer.Serialize(new { filters = twentyRules, program });

        async Task<List<string?>> ReadSummaries(string path, string? filter = null, string? search = null)
        {
            await using var command = Query(connection, 1, 100, filters: filter, groupPath: path, search: search);
            command.Transaction = (SqlTransaction)transaction;
            await using var reader = await command.ExecuteReaderAsync(token);
            var summaries = new List<string?>();
            var summaryOrdinal = reader.GetOrdinal("Summary");
            while (await reader.ReadAsync(token))
                summaries.Add(reader.IsDBNull(summaryOrdinal) ? null : reader.GetString(summaryOrdinal));
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(summaries.Count);
            return summaries;
        }

        var nullKey = """[{"id":"CreatedBy","value":"benchmark-drilldown"},{"id":"Summary","value":null},{"id":"UpdatedAt","value":"2026-12-25"}]""";
        var emptyKey = nullKey.Replace("\"value\":null", "\"value\":\"\"", StringComparison.Ordinal);
        (await ReadSummaries(nullKey, filterProgram)).Should().Equal((string?)null);
        (await ReadSummaries(emptyKey, filterProgram)).Should().Equal("");

        await using var findId = connection.CreateCommand();
        findId.Transaction = (SqlTransaction)transaction;
        findId.CommandText = "SELECT Id FROM dbo.WeatherForecasts WHERE CreatedBy = 'benchmark-drilldown' AND Summary IS NULL;";
        var id = (int)(await findId.ExecuteScalarAsync(token))!;
        var idPath = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = "Id", value = id } });
        (await ReadSummaries(idPath, filterProgram)).Should().Equal((string?)null);
        foreach (var (op, value) in new[] { ("contains", "%_["), ("startswith", "prefix%_["), ("endswith", "[suffix]") })
        {
            var filter = System.Text.Json.JsonSerializer.Serialize(new[] { new { id = "Summary", @operator = op, value } });
            (await ReadSummaries(group, filter)).Should().Equal("prefix%_[suffix]");
        }

        (await ReadSummaries(group, """[{"id":"Summary","operator":"notcontains","value":"%_["}]"""))
            .Should().Equal(null, "", "prefixXXsuffix");
        (await ReadSummaries(group, search: "%_[")).Should().Equal("prefix%_[suffix]");
        await transaction.RollbackAsync(token);
    }

    [Fact(Skip = "Requires the disposable benchmark database.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "GridBenchmark")]
    public async Task BroadMultiLevelGroup_RejectsOversizedSourceEvenWithFewDescendants()
    {
        var token = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync(token);
        await using var command = Query(connection, 1, 1, "[\"CreatedBy\",\"TemperatureC\"]");
        if (RowCount <= 100000)
        {
            await using var reader = await command.ExecuteReaderAsync(token);
            var count = 0;
            while (await reader.ReadAsync(token)) count++;
            count.Should().Be(26); // one top group, 25 temperature groups
            Assert.True(await reader.NextResultAsync(token));
            Assert.True(await reader.ReadAsync(token));
            reader.GetInt32(0).Should().Be(1);
        }
        else
        {
            var failure = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) { }
            });
            failure.Number.Should().Be(50003);
            failure.Message.Should().Contain("100000");
        }
    }
}
