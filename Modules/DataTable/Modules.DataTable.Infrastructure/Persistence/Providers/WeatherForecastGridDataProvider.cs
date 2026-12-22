using System.Data;
using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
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
        CancellationToken cancellationToken) =>
        ExecuteQueryAsync(
            async (connection, token) =>
            {
                var parameters = new
                {
                    Search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search,
                    SortingJson = JsonSerializer.Serialize(request.Sorting, JsonOptions),
                    FiltersJson = JsonSerializer.Serialize(request.Filters, JsonOptions),
                    GroupBy = string.IsNullOrWhiteSpace(request.GroupBy) ? null : request.GroupBy.Trim(),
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
                        .ToDictionary(pair => pair.Key, pair => pair.Value))
                    .ToList();

                return PaginatedResponse<Dictionary<string, object>>.Create(
                    items,
                    request.Page,
                    request.PageSize,
                    totalCount);
            },
            cancellationToken);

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
                return SqlErrorClassification.Classify(exception, DataTableErrors.DataError);
            },
            cancellationToken);
}
