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
        string? filters = null)
    {
        var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "dbo.sp_WeatherForecast_GridData";
        command.Parameters.Add("@Page", SqlDbType.Int).Value = page;
        command.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;
        command.Parameters.Add("@SortingJson", SqlDbType.NVarChar, -1).Value = "[{\"id\":\"TemperatureC\",\"desc\":false}]";
        if (groups is not null) command.Parameters.Add("@GroupByJson", SqlDbType.NVarChar, -1).Value = groups;
        if (filters is not null) command.Parameters.Add("@FiltersJson", SqlDbType.NVarChar, -1).Value = filters;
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
