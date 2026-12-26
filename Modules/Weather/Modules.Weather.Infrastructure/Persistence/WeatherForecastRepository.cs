using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Weather.Contracts;
using Modules.Weather.Persistence;
using ResulTus;
using ResulTus.Extensions;

using Modules.Weather.Errors;

namespace Modules.Weather.Infrastructure.Persistence;

/// <summary>
/// Dapper implementation of <see cref="IWeatherForecastRepository"/> over the
/// <c>dbo.WeatherForecast_*</c> stored procedures.
/// </summary>
/// <param name="connectionFactory">The connection factory.</param>
/// <param name="logger">The logger that records the captured exception with its stack trace.</param>
public sealed class WeatherForecastRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<WeatherForecastRepository> logger) : IWeatherForecastRepository
{
    /// <inheritdoc />
    public Task<Result<PaginatedResponse<WeatherForecastDto>>> GetAllAsync(
        PaginationRequest pagination,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var parameters = new { pagination.Page, pagination.PageSize };

                using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
                    "dbo.WeatherForecast_GetAll",
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                var rawItems = (await multi.ReadAsync<dynamic>()).ToList();
                var totalCount = await multi.ReadSingleAsync<int>();

                var items = rawItems.Select(ToDto).ToList();

                return PaginatedResponse<WeatherForecastDto>.Create(
                    items,
                    pagination.Page,
                    pagination.PageSize,
                    totalCount);
            },
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<WeatherForecastDto>> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var loaded = await ExecuteAsync(
            async (connection, token) =>
            {
                var raw = await connection.QuerySingleOrDefaultAsync<dynamic>(new CommandDefinition(
                    "dbo.WeatherForecast_GetById",
                    new { Id = id },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return raw is null ? null : ToDto(raw);
            },
            cancellationToken);

        return loaded.Ensure(item => item is not null, () => WeatherErrors.ForecastNotFound(id))
            .Map(item => (WeatherForecastDto)item!);
    }

    /// <inheritdoc />
    public Task<Result<WeatherForecastDto>> CreateAsync(
        WeatherForecastDto entity,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            async (connection, token) =>
            {
                var parameters = new
                {
                    Date = entity.Date.ToDateTime(TimeOnly.MinValue),
                    entity.TemperatureC,
                    entity.Summary
                };

                var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "dbo.WeatherForecast_Create",
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: token));

                return new WeatherForecastDto
                {
                    Id = id,
                    Date = entity.Date,
                    TemperatureC = entity.TemperatureC,
                    Summary = entity.Summary
                };
            },
            cancellationToken);

    /// <inheritdoc />
    public async Task<Result<WeatherForecastDto>> UpdateAsync(
        int id,
        WeatherForecastDto entity,
        CancellationToken cancellationToken = default)
    {
        var updated = await ExecuteAsync(
            (connection, token) => connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "dbo.WeatherForecast_Update",
                new
                {
                    Id = id,
                    Date = entity.Date.ToDateTime(TimeOnly.MinValue),
                    entity.TemperatureC,
                    entity.Summary
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            cancellationToken);

        return updated.Ensure(rows => rows == 1, () => WeatherErrors.ForecastNotFound(id))
            .Map(_ => new WeatherForecastDto
            {
                Id = id,
                Date = entity.Date,
                TemperatureC = entity.TemperatureC,
                Summary = entity.Summary
            });
    }

    /// <inheritdoc />
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var deleted = await ExecuteAsync(
            (connection, token) => connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "dbo.WeatherForecast_Delete",
                new { Id = id },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            cancellationToken);

        return deleted.Ensure(rows => rows == 1, () => WeatherErrors.ForecastNotFound(id)).ToUnitResult();
    }

    private static WeatherForecastDto ToDto(dynamic raw) => new()
    {
        Id = (int)raw.Id,
        Date = DateOnly.FromDateTime((DateTime)raw.Date),
        TemperatureC = (int)raw.TemperatureC,
        Summary = (string?)raw.Summary ?? string.Empty
    };

    private async Task<Result<T>> ExecuteAsync<T>(
        Func<DbConnection, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken) =>
        await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                await connection.OpenAsync(token);
                return await operation(connection, token);
            },
            ClassifyFailure,
            cancellationToken);

    /// <summary>
    /// Logs the exception with its stack trace, then classifies it into a client-safe error.
    /// </summary>
    /// <param name="exception">The exception captured by <c>Result.TryAsync</c>.</param>
    /// <returns>The classified error.</returns>
    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(
            exception,
            "A database operation failed in {Repository}.",
            nameof(WeatherForecastRepository));

        return SqlErrorClassification.Classify(exception);
    }
}
