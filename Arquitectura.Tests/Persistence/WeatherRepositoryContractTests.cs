using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Infrastructure.Persistence;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class WeatherRepositoryContractTests
{
    private static WeatherForecastDto Forecast() => new()
    {
        Date = new DateOnly(2026, 12, 27),
        TemperatureC = 15,
        Summary = "Fixture"
    };

    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 7)]
    [InlineData(99, 8)]
    public async Task InvalidUpdateReceiptCannotBecomeFalseSuccess(int status, int byteCount)
    {
        var token = TestContext.Current.CancellationToken;
        var expectedVersion = Convert.FromHexString("0011223344556677");
        object version = byteCount < 0 ? DBNull.Value : new byte[byteCount];
        using var fixture = new LabRequestSqlFixture(
            [("Status", typeof(int), status), ("Version", typeof(byte[]), version)]);
        var repository = new WeatherForecastRepository(fixture.ConnectionFactory, new RecordingLogger<WeatherForecastRepository>());

        var result = await repository.UpdateAsync(42, Forecast(), expectedVersion, token);

        var error = result.ShouldFail();
        error.Code.Should().Be("WEATHERFORECAST_WRITE_ERROR");
        error.Type.Should().Be(ErrorType.Unexpected);
        fixture.Value("Id").Should().Be(42);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(expectedVersion);
    }

    [Theory]
    [InlineData(42, -1)]
    [InlineData(42, 7)]
    [InlineData(0, 8)]
    public async Task InvalidCreateReceiptCannotBecomeFalseSuccess(int id, int byteCount)
    {
        var token = TestContext.Current.CancellationToken;
        object version = byteCount < 0 ? DBNull.Value : new byte[byteCount];
        using var fixture = new LabRequestSqlFixture(
            [("Id", typeof(int), id), ("Version", typeof(byte[]), version)]);
        var repository = new WeatherForecastRepository(fixture.ConnectionFactory, new RecordingLogger<WeatherForecastRepository>());

        var error = (await repository.CreateAsync(Forecast(), token)).ShouldFail();

        error.Code.Should().Be("WEATHERFORECAST_WRITE_ERROR");
        error.Type.Should().Be(ErrorType.Unexpected);
    }
}
