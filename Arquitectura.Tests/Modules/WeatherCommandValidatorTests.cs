using ResulTus.Testing;
using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class WeatherCommandValidatorTests
{
    private readonly CreateWeatherForecastCommandValidator _validator = new();

    [Fact]
    public void ValidCommand_Passes()
    {
        var command = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            TemperatureC = 20,
            Summary = "Warm"
        });

        _validator.TestValidate(command).IsValid.Should().BeTrue();
    }

    [Fact]
    public void PastDate_Fails()
    {
        var command = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
            TemperatureC = 20,
            Summary = "Warm"
        });

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Request.Date);
    }

    [Fact]
    public void OutOfRangeTemperature_Fails()
    {
        var command = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            TemperatureC = 500,
            Summary = "Hot"
        });

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Request.TemperatureC);
    }

    [Fact]
    public void EmptySummary_Fails()
    {
        var command = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            TemperatureC = 20,
            Summary = string.Empty
        });

        _validator.TestValidate(command).ShouldHaveValidationErrorFor(x => x.Request.Summary);
    }

    [Theory]
    [InlineData("0011223344556677", true)]
    [InlineData("AbCdEf0011223344", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("001122334455667", false)]
    [InlineData("001122334455667G", false)]
    [InlineData("001122334455667700", false)]
    public void ExpectedVersionIsExactlySixteenHexDigits(string? version, bool valid)
    {
        var request = new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            TemperatureC = 20,
            Summary = "Warm"
        };
        new UpdateWeatherForecastCommandValidator().TestValidate(new UpdateWeatherForecastCommand(42, request, version))
            .IsValid.Should().Be(valid);
        new DeleteWeatherForecastCommandValidator().TestValidate(new DeleteWeatherForecastCommand(42, version))
            .IsValid.Should().Be(valid);
    }

    [Fact]
    public void TodayIsAValidForecastDateIncludingTemperatureAndSummaryBounds()
    {
        // Retry only if UTC day rolls over across validation; production reads UTC now.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var cold = _validator.TestValidate(new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
            {
                Date = today, TemperatureC = -100, Summary = new string('s', 500)
            }));
            var hot = _validator.TestValidate(new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
            {
                Date = today, TemperatureC = 100, Summary = "Warm"
            }));
            if (today != DateOnly.FromDateTime(DateTime.UtcNow) && attempt == 0)
                continue;
            cold.IsValid.Should().BeTrue();
            hot.IsValid.Should().BeTrue();
            break;
        }
    }
}
