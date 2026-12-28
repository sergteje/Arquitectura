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
    public async Task<Result<WeatherForecastDto>> CreateAsync(
        WeatherForecastDto entity,
        CancellationToken cancellationToken = default)
    {
        var created = await ExecuteAsync(
            (connection, token) => connection.QuerySingleAsync<CreatedForecast>(new CommandDefinition(
                "dbo.WeatherForecast_Create",
                new
                {
                    Date = entity.Date.ToDateTime(TimeOnly.MinValue),
                    entity.TemperatureC,
                    entity.Summary
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            cancellationToken);

        return created.Ensure(item => item.Id > 0 && item.Version is { Length: 8 }, WeatherErrors.WriteError)
            .Map(item => WithVersion(item.Id, entity, item.Version!));
    }

    /// <inheritdoc />
    public async Task<Result<WeatherForecastDto>> UpdateAsync(
        int id,
        WeatherForecastDto entity,
        byte[] expectedVersion,
        CancellationToken cancellationToken = default)
    {
        var updated = await ExecuteAsync(
            (connection, token) => connection.QuerySingleAsync<UpdateOutcome>(new CommandDefinition(
                "dbo.WeatherForecast_Update",
                new
                {
                    Id = id,
                    Date = entity.Date.ToDateTime(TimeOnly.MinValue),
                    entity.TemperatureC,
                    entity.Summary,
                    ExpectedVersion = expectedVersion
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            cancellationToken);

        return updated.Bind(outcome => outcome.Status switch
        {
            0 when outcome.Version is { Length: 8 } version => Result<WeatherForecastDto>.Success(WithVersion(id, entity, version)),
            1 => Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastNotFound(id)),
            2 => Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastConflict(id)),
            _ => Result<WeatherForecastDto>.Failure(WeatherErrors.WriteError())
        });
    }

    /// <inheritdoc />
    public async Task<Result> DeleteAsync(int id, byte[] expectedVersion, CancellationToken cancellationToken = default)
    {
        var deleted = await ExecuteAsync(
            (connection, token) => connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "dbo.WeatherForecast_Delete",
                new { Id = id, ExpectedVersion = expectedVersion },
                commandType: CommandType.StoredProcedure,
                cancellationToken: token)),
            cancellationToken);

        return deleted.Bind(status => status switch
        {
            0 => Result.Success(),
            1 => Result.Failure(WeatherErrors.ForecastNotFound(id)),
            2 => Result.Failure(WeatherErrors.ForecastConflict(id)),
            _ => Result.Failure(WeatherErrors.WriteError())
        });
    }

    private static WeatherForecastDto WithVersion(int id, WeatherForecastDto entity, byte[] version) => new()
    {
        Id = id,
        Date = entity.Date,
        TemperatureC = entity.TemperatureC,
        Summary = entity.Summary,
        Version = Convert.ToHexString(version)
    };

    private static WeatherForecastDto ToDto(dynamic raw) => new()
    {
        Id = (int)raw.Id,
        Date = DateOnly.FromDateTime((DateTime)raw.Date),
        TemperatureC = (int)raw.TemperatureC,
        Summary = (string?)raw.Summary ?? string.Empty,
        Version = Convert.ToHexString((byte[])raw.Version)
    };

    private sealed class CreatedForecast
    {
        public int Id { get; set; }
        public byte[]? Version { get; set; }
    }

    private sealed class UpdateOutcome
    {
        public int Status { get; set; }
        public byte[]? Version { get; set; }
    }

    private async Task<Result<T>> ExecuteAsync<T>(
        Func<DbConnection, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        return await Result.TryAsync(
            async token =>
            {
                await using var connection = connectionFactory.CreateConnection();
                await connection.OpenAsync(token);
                return await operation(connection, token);
            },
            exception =>
            {
                var error = ClassifyFailure(exception);
                var sql = exception as Microsoft.Data.SqlClient.SqlException;
                // TEMPORARY CI DIAGNOSTIC: structured safe scalar fields only.
                Console.WriteLine("CANCEL_DIAGNOSTIC " + System.Text.Json.JsonSerializer.Serialize(new
                {
                    type = exception.GetType().FullName,
                    number = sql?.Number,
                    errors = sql?.Errors.Cast<Microsoft.Data.SqlClient.SqlError>()
                        .Select(e => new { number = e.Number, severity = e.Class, state = e.State }).ToArray(),
                    callerCancelled = cancellationToken.IsCancellationRequested,
                    elapsedMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    traceId = System.Diagnostics.Activity.Current?.TraceId.ToString(),
                    code = error.Code
                }));
                return error;
            },
            cancellationToken);
    }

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
