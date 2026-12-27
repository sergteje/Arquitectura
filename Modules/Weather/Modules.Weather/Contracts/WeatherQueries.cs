using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;

namespace Modules.Weather.Contracts;

/// <summary>Reads one page of forecasts; cached and retried because it is idempotent.</summary>
/// <param name="Pagination">The page selector.</param>
public record GetWeatherForecastQuery(PaginationRequest Pagination)
    : IQuery<PaginatedResponse<WeatherForecastDto>>, ICachableQuery, IResilientRequest
{
    /// <inheritdoc />
    public string CacheKeyPrefix => WeatherCacheKeys.Prefix;

    /// <inheritdoc />
    public string GetCacheKey() => WeatherCacheKeys.ForPage(Pagination.Page, Pagination.PageSize);
}

/// <summary>Reads a single forecast from SQL by default; cache is explicitly opt-in for tolerant display.</summary>
/// <param name="Id">The forecast identifier.</param>
/// <param name="Fresh">Defaults to SQL authority; false opts in to best-effort cached display.</param>
public record GetWeatherForecastByIdQuery(int Id, bool Fresh = true)
    : IQuery<WeatherForecastDto>, ICachableQuery, IResilientRequest
{
    /// <inheritdoc />
    public string CacheKeyPrefix => WeatherCacheKeys.Prefix;

    /// <inheritdoc />
    public string GetCacheKey() => WeatherCacheKeys.ForId(Id);
}
