using ResulTus.Testing;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class WeatherCommandValidatorTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
    private readonly CreateWeatherForecastCommandValidator _validator;

    public WeatherCommandValidatorTests()
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Fixture+14", TimeSpan.FromHours(14), "Fixture+14", "Fixture+14"));
        _validator = new CreateWeatherForecastCommandValidator(_clock);
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);

    [Fact]
    public void ValidCommand_Passes()
    {
        var command = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = Today.AddDays(1),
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
            Date = Today.AddDays(-1),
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
            Date = Today.AddDays(1),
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
            Date = Today.AddDays(1),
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
            Date = Today.AddDays(-1),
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
        var today = Today;
        var cold = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = today, TemperatureC = -100, Summary = new string('s', 500)
        });
        var hot = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = today, TemperatureC = 100, Summary = "Warm"
        });

        // Local date is already March 1, but the existing contract uses UTC.
        _validator.TestValidate(cold).IsValid.Should().BeTrue();
        _validator.TestValidate(hot).IsValid.Should().BeTrue();

        _clock.Advance(TimeSpan.FromSeconds(1)); // midnight UTC, same validator instance
        Today.Should().Be(today.AddDays(1));
        _validator.TestValidate(cold).ShouldHaveValidationErrorFor(x => x.Request.Date);
        _validator.TestValidate(hot).ShouldHaveValidationErrorFor(x => x.Request.Date);
        _validator.TestValidate(new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = Today, TemperatureC = 20, Summary = "Warm"
        })).IsValid.Should().BeTrue();
    }
}
