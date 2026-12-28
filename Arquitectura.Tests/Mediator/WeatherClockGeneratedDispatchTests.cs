using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Modules.Weather.Contracts;
using Modules.Weather.Infrastructure.DependencyInjection;
using Modules.Weather.Persistence;
using Moq;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class WeatherClockGeneratedDispatchTests
{
    [Fact]
    public void StandaloneWeatherModuleRegistersOneDefaultClockAndPreservesOverrides()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var defaults = new ServiceCollection().AddWeatherModule(configuration).BuildServiceProvider();
        defaults.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(TimeProvider.System);
        defaults.GetRequiredService<IContractValidator<CreateWeatherForecastCommand>>().Should().NotBeNull();

        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
        using var overridden = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddWeatherModule(configuration).BuildServiceProvider();
        overridden.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        var validator = overridden.GetRequiredService<IContractValidator<CreateWeatherForecastCommand>>();
        using var scope = overridden.CreateScope();
        scope.ServiceProvider.GetRequiredService<IContractValidator<CreateWeatherForecastCommand>>().Should().BeSameAs(validator);
    }

    [Fact]
    public async Task GeneratedMediatorUsesTheOverriddenClockAcrossUtcMidnightWithoutCallingInvalidWrites()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Fixture+14", TimeSpan.FromHours(14), "Fixture+14", "Fixture+14"));
        var date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var request = new CreateWeatherForecastCommand(new CreateWeatherForecastRequest
        {
            Date = date, TemperatureC = 20, Summary = "Warm"
        });
        var forecast = new WeatherForecastDto
        {
            Id = 17, Date = date, TemperatureC = 20, Summary = "Warm", Version = "0011223344556677"
        };
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.CreateAsync(It.Is<WeatherForecastDto>(dto => dto.Id == 0 &&
            dto.Date == date && dto.TemperatureC == 20 && dto.Summary == "Warm"), token))
            .ReturnsAsync(Result<WeatherForecastDto>.Success(forecast));
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.InvalidateGenerationAsync(WeatherCacheKeys.Prefix, CancellationToken.None)).ReturnsAsync(true);

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "false");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IWeatherForecastRepository>();
                services.AddSingleton(repository.Object);
                services.RemoveAll<IDistributedCacheService>();
                services.AddSingleton(cache.Object);
            });
        });
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        (await mediator.Send<CreateWeatherForecastCommand, Result<WeatherForecastDto, RequestError>>(request, token))
            .ShouldSucceed().Should().BeSameAs(forecast);

        clock.Advance(TimeSpan.FromSeconds(1));
        var error = (await mediator.Send<CreateWeatherForecastCommand, Result<WeatherForecastDto, RequestError>>(request, token))
            .ShouldFail();
        error.Error.Code.Should().Be("VALIDATION_ERROR");
        error.ValidationErrors!.Issues.Should().ContainSingle(issue => issue.Field == "Request.Date" &&
            issue.Code == "Contract.Must" && issue.Message == "Date cannot be in the past");

        repository.Verify(x => x.CreateAsync(It.IsAny<WeatherForecastDto>(), token), Times.Once);
        cache.Verify(x => x.InvalidateGenerationAsync(WeatherCacheKeys.Prefix, CancellationToken.None), Times.Once);
        repository.VerifyNoOtherCalls();
        cache.VerifyNoOtherCalls();
    }
}
