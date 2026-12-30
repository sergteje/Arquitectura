using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;
using Modules.Weather.Contracts;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class WeatherWireContractTests
{
    [Fact]
    public void ForecastSummaryDefaultsToEmptyWhenConstructedOrOmittedFromJson()
    {
        Assert.Equal(string.Empty, new WeatherForecastDto().Summary);

        var forecast = JsonSerializer.Deserialize<WeatherForecastDto>("{}");
        Assert.NotNull(forecast);
        Assert.Equal(string.Empty, forecast.Summary);
    }

    [Fact]
    public void CreateAndUpdateSummaryDefaultToEmptyWhenConstructedOrOmittedFromJson()
    {
        Assert.Equal(string.Empty, new CreateWeatherForecastRequest().Summary);
        Assert.Equal(string.Empty, new UpdateWeatherForecastRequest().Summary);

        var create = JsonSerializer.Deserialize<CreateWeatherForecastRequest>("{}");
        var update = JsonSerializer.Deserialize<UpdateWeatherForecastRequest>("{}");
        Assert.NotNull(create);
        Assert.NotNull(update);
        Assert.Equal(string.Empty, create.Summary);
        Assert.Equal(string.Empty, update.Summary);
    }

    [Fact]
    public void WeatherWriteCommandsExposeTheSharedCacheInvalidationPrefix()
    {
        var request = new CreateWeatherForecastRequest();
        ICacheInvalidatingRequest[] commands =
        [
            new CreateWeatherForecastCommand(request),
            new UpdateWeatherForecastCommand(7, request, "0000000000000001"),
            new DeleteWeatherForecastCommand(7, "0000000000000001")
        ];

        foreach (var command in commands)
        {
            Assert.Equal(WeatherCacheKeys.Prefix, Assert.Single(command.CacheKeyPrefixes));
        }
    }
}
