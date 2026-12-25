using System.Data;
using Microsoft.Data.SqlClient;
using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class GridBenchmarkContractTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_GRID_BENCHMARK") == "1";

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

    [Fact(Skip = "Requires the disposable 20000-row benchmark database.", SkipUnless = nameof(Enabled))]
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
            reader.GetInt32(0).Should().Be(20000);
            return ids;
        }

        var first = await ReadPage(1);
        var second = await ReadPage(2);
        first.Should().HaveCount(100).And.BeInAscendingOrder();
        second.Should().HaveCount(100).And.BeInAscendingOrder();
        first.Intersect(second).Should().BeEmpty();
        first.Should().Equal(await ReadPage(1));
        (await ReadPage(191)).Should().HaveCount(100);
    }

    [Fact(Skip = "Requires the disposable 20000-row benchmark database.", SkipUnless = nameof(Enabled))]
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

        await using (var command = Query(connection, 1, 1, "[\"CreatedBy\",\"Id\"]"))
        {
            var failure = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var reader = await command.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) { }
            });
            failure.Number.Should().Be(50003);
        }
    }
}
