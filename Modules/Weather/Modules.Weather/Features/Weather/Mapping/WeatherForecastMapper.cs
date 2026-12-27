using Modules.Weather.Contracts;
using ResulTus.Mapper;

namespace Modules.Weather.Features.Weather.Mapping;

/// <summary>Compile-time mapping from weather request payloads to forecast DTOs.</summary>
[Mapper]
[MapStrictSource(true)]
[MapStrictTarget(true)]
public partial class WeatherForecastMapper
{
    /// <summary>Shared stateless mapper instance.</summary>
    public static WeatherForecastMapper Instance { get; } = new();

    /// <summary>Maps a create/update payload to the DTO passed to persistence.</summary>
    /// <param name="source">The incoming request payload.</param>
    /// <returns>The mapped forecast DTO with default identity.</returns>
    [MapIgnoreTarget(nameof(WeatherForecastDto.Id))]
    [MapIgnoreTarget(nameof(WeatherForecastDto.Version))]
    public partial WeatherForecastDto ToDto(CreateWeatherForecastRequest source);
}
