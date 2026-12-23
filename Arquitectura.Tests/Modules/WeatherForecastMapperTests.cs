using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Mapping;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class WeatherForecastMapperTests
{
    [Fact]
    public void ToDto_MapsRequestAndLeavesIdentityDefault()
    {
        var request = new CreateWeatherForecastRequest
        {
            Date = new DateOnly(2026, 12, 23),
            TemperatureC = 21,
            Summary = "Mild"
        };

        var dto = WeatherForecastMapper.Instance.ToDto(request);

        dto.Id.Should().Be(0);
        dto.Date.Should().Be(request.Date);
        dto.TemperatureC.Should().Be(21);
        dto.Summary.Should().Be("Mild");
        dto.TemperatureF.Should().Be(32 + (int)(21 / 0.5556));
    }
}
