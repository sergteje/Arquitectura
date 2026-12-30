using ResulTus;

namespace Modules.Weather.Errors;

/// <summary>Errors owned by the Weather module.</summary>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class WeatherErrors
{
    /// <summary>No forecast matches the identifier.</summary>
    /// <param name="id">The identifier that was searched.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("WEATHERFORECAST_NOT_FOUND", ErrorType.NotFound, "Weather forecast with id '{id}' was not found")]
    public static partial Error ForecastNotFound(int id);
    /// <summary>The forecast changed since the caller read it.</summary>
    [ErrorFactory("WEATHERFORECAST_CONFLICT", ErrorType.Conflict, "Weather forecast with id '{id}' has changed. Reload it before trying again")]
    public static partial Error ForecastConflict(int id);

    /// <summary>The expected rowversion is not exactly eight bytes encoded as hexadecimal.</summary>
    [ErrorFactory("WEATHERFORECAST_INVALID_VERSION", ErrorType.Validation, "ExpectedVersion must contain exactly 16 hexadecimal characters")]
    public static partial Error InvalidVersion();

    /// <summary>Persistence returned an unexpected mutation result.</summary>
    [ErrorFactory("WEATHERFORECAST_WRITE_ERROR", ErrorType.Unexpected, "Weather forecast persistence returned an unexpected result")]
    public static partial Error WriteError();
}
