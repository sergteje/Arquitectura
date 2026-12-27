using System.Reflection;
using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Mapping;
using ResulTus.Mapper;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class WeatherForecastMapperTests
{
    [Fact]
    public void MapperRequiresExplicitCoverageAndOnlyIgnoresPersistenceOwnedMembers()
    {
        var mapper = typeof(WeatherForecastMapper);
        mapper.GetCustomAttribute<MapStrictSourceAttribute>()!.Enabled.Should().BeTrue();
        mapper.GetCustomAttribute<MapStrictTargetAttribute>()!.Enabled.Should().BeTrue();
        var method = mapper.GetMethod(nameof(WeatherForecastMapper.ToDto), [typeof(CreateWeatherForecastRequest)])!;
        method.GetCustomAttribute<MapStrictSourceAttribute>().Should().BeNull();
        method.GetCustomAttribute<MapStrictTargetAttribute>().Should().BeNull();
        method.GetCustomAttributes<MapIgnoreTargetAttribute>().Select(attribute => attribute.Member)
            .Should().BeEquivalentTo(new[] { nameof(WeatherForecastDto.Id), nameof(WeatherForecastDto.Version) });
        method.GetCustomAttributes<MapIgnoreSourceAttribute>().Should().BeEmpty();
    }

    [Theory]
    [InlineData(21, "Mild")]
    [InlineData(-40, "Cold")]
    [InlineData(0, "Cero")]
    public void ToDto_MapsRequestAndLeavesPersistenceFieldsDefault(int temperature, string summary)
    {
        var request = new CreateWeatherForecastRequest
        {
            Date = new DateOnly(2026, 12, 23),
            TemperatureC = temperature,
            Summary = summary
        };

        var dto = WeatherForecastMapper.Instance.ToDto(request);

        dto.Id.Should().Be(0);
        dto.Version.Should().BeEmpty();
        dto.Date.Should().Be(request.Date);
        dto.TemperatureC.Should().Be(request.TemperatureC);
        dto.Summary.Should().Be(request.Summary);
        dto.TemperatureF.Should().Be(32 + (int)(temperature / 0.5556));
    }

    [Fact]
    public void ToDto_DerivedUpdateKeepsExpectedVersionSeparateFromPersistenceVersion()
    {
        var request = new UpdateWeatherForecastRequest
        {
            Date = new DateOnly(2026, 12, 24),
            TemperatureC = -10,
            Summary = "Snow",
            ExpectedVersion = "0011223344556677"
        };

        // The declared mapper source is CreateWeatherForecastRequest, not the derived update payload.
        var dto = WeatherForecastMapper.Instance.ToDto(request);

        dto.Date.Should().Be(request.Date);
        dto.TemperatureC.Should().Be(request.TemperatureC);
        dto.Summary.Should().Be(request.Summary);
        dto.Id.Should().Be(0);
        dto.Version.Should().BeEmpty();
        request.ExpectedVersion.Should().Be("0011223344556677");
    }
}
