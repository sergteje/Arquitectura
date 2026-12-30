using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;
using Moq;
using Modules.Weather.Infrastructure.Jobs;
using Xunit;

namespace Arquitectura.Tests.Jobs;

public sealed class WeatherScheduleContractTests
{
    [Fact]
    public void RegistersAllFourRecurringSchedulesWithExactTargets()
    {
        var scheduler = new Mock<IRecurringJobScheduler>(MockBehavior.Strict);
        scheduler.Setup(x => x.AddOrUpdate<WeatherForecastJobs>(It.IsAny<string>(),
            It.IsAny<Expression<Func<WeatherForecastJobs, Task>>>(), It.IsAny<string>()));
        var weather = new WeatherJobScheduler(scheduler.Object);

        weather.ScheduleCleanupOldForecasts();
        weather.ScheduleDailyReport();
        weather.ScheduleWeatherCheck();
        weather.ScheduleExternalSync();

        scheduler.Verify(x => x.AddOrUpdate<WeatherForecastJobs>("cleanup-old-forecasts",
            It.Is<Expression<Func<WeatherForecastJobs, Task>>>(m => ((MethodCallExpression)m.Body).Method.Name == nameof(WeatherForecastJobs.CleanupOldForecasts)), "0 2 * * *"), Times.Once);
        scheduler.Verify(x => x.AddOrUpdate<WeatherForecastJobs>("daily-report",
            It.Is<Expression<Func<WeatherForecastJobs, Task>>>(m => ((MethodCallExpression)m.Body).Method.Name == nameof(WeatherForecastJobs.GenerateDailyReport)), "0 8 * * *"), Times.Once);
        scheduler.Verify(x => x.AddOrUpdate<WeatherForecastJobs>("weather-check",
            It.Is<Expression<Func<WeatherForecastJobs, Task>>>(m => ((MethodCallExpression)m.Body).Method.Name == nameof(WeatherForecastJobs.CheckForExtremeWeather)), "*/30 * * * *"), Times.Once);
        scheduler.Verify(x => x.AddOrUpdate<WeatherForecastJobs>("external-sync",
            It.Is<Expression<Func<WeatherForecastJobs, Task>>>(m => ((MethodCallExpression)m.Body).Method.Name == nameof(WeatherForecastJobs.SyncExternalWeatherData)), "0 * * * *"), Times.Once);
        scheduler.VerifyNoOtherCalls();
    }
}
