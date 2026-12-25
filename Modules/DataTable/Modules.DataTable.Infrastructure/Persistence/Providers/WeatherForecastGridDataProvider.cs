using System.Data;
using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Providers;
using ResulTus;

namespace Modules.DataTable.Infrastructure.Persistence.Providers;

/// <summary>Dapper grid data provider for the WeatherForecasts table.</summary>
/// <param name="connectionFactory">The connection factory.</param>
/// <param name="logger">The logger that records the captured exception with its stack trace.</param>
public sealed class WeatherForecastGridDataProvider(
    IDbConnectionFactory connectionFactory,
    ILogger<WeatherForecastGridDataProvider> logger) : IGridDataProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public string TableKey => "WeatherForecasts";

    /// <inheritdoc />
    public Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        DataTableQueryRequestDto request,
        DataTableDefinitionDto definition,
        CancellationToken cancellationToken) =>
        ExecuteQueryAsync(
            async (connection, token) =>
            {
                var groupBy = request.GroupBy is { Count: > 0 }
                    ? request.GroupBy.Select(column => column.Trim()).ToList()
                    : null;
                var parameters = new
                {
                    Search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search,
                    SortingJson = JsonSerializer.Serialize(request.Sorting, JsonOptions),
                    FiltersJson = SerializeFilters(request),
                    GroupBy = groupBy is { Count: 1 } ? groupBy[0] : null,
                    GroupByJson = groupBy is null ? null : JsonSerializer.Serialize(groupBy, JsonOptions),
                    GroupPathJson = request.GroupPath is null ? null : JsonSerializer.Serialize(request.GroupPath, JsonOptions),
                    AggregatesJson = GridAggregatePlan.Build(definition),
                    request.Page,
                    request.PageSize
                };

                using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
                    "sp_WeatherForecast_GridData",
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                var rows = (await multi.ReadAsync()).ToList();
                var totalCount = await multi.ReadFirstAsync<int>();

                var items = rows
                    .Select(row => ((IDictionary<string, object>)row)
                        .Where(pair => GridAccessPolicy.IsSharedColumn(TableKey, pair.Key) || GridAccessPolicy.IsGroupMetadata(pair.Key))
                        .ToDictionary(pair => pair.Key, pair => pair.Value))
                    .ToList();

                return PaginatedResponse<Dictionary<string, object>>.Create(
                    items,
                    request.Page,
                    request.PageSize,
                    totalCount);
            },
            cancellationToken);

    private static string SerializeFilters(DataTableQueryRequestDto request)
    {
        if (request.FilterGroup is not { } group)
        {
            return JsonSerializer.Serialize(request.Filters, JsonOptions);
        }

        const int and = -1;
        const int or = -2;
        var filters = new List<DataTableFilterDto>();
        var program = new List<int>();

        void AddRule(DataTableFilterDto rule)
        {
            program.Add(filters.Count);
            filters.Add(rule);
        }

        void AddGroup(DataTableFilterGroupDto node)
        {
            var start = program.Count;
            var operation = node.Operator == "and" ? and : or;
            foreach (var rule in node.Filters)
            {
                var appendOperator = program.Count > start;
                AddRule(rule);
                if (appendOperator)
                {
                    program.Add(operation);
                }
            }

            foreach (var child in node.Groups)
            {
                var appendOperator = program.Count > start;
                AddGroup(child);
                if (appendOperator)
                {
                    program.Add(operation);
                }
            }
        }

        AddGroup(group);
        foreach (var filter in request.Filters)
        {
            AddRule(filter);
            program.Add(and);
        }

        return JsonSerializer.Serialize(new { Filters = filters, Program = program }, JsonOptions);
    }

    private async Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteQueryAsync(
        Func<DbConnection, CancellationToken, Task<PaginatedResponse<Dictionary<string, object>>>> operation,
        CancellationToken cancellationToken) =>
        await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                await connection.OpenAsync(token);
                return await operation(connection, token);
            },
            exception =>
            {
                logger.LogError(
                    exception,
                    "A grid data query failed in {Provider}.",
                    nameof(WeatherForecastGridDataProvider));
                return exception is SqlException { Number: 50003 }
                    ? DataTableErrors.GroupLimitExceeded()
                    : SqlErrorClassification.Classify(exception, DataTableErrors.DataError);
            },
            cancellationToken);
}
