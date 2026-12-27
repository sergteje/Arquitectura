using Modules.Weather.Errors;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Weather.Features.Weather;

internal static class WeatherVersion
{
    internal static bool IsValid(string? value) => value is { Length: 16 } && value.All(Uri.IsHexDigit);

    internal static Result<byte[]> Parse(string? value) => Result<string>.Success(value ?? string.Empty)
        .Ensure(IsValid, WeatherErrors.InvalidVersion)
        .Map(value => Convert.FromHexString(value));
}
