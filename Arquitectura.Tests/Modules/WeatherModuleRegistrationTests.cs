using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using Modules.Weather.Infrastructure.DependencyInjection;
using Modules.Weather.Infrastructure.Jobs;
using Modules.Weather.Infrastructure.Persistence;
using Modules.Weather.Persistence;
using ResulTus.Contracts;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class WeatherModuleRegistrationTests
{
    [Fact]
    public void WeatherModuleRegistersDefaultClockValidatorsAndRepository()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        Assert.Same(services, services.AddWeatherModule(configuration));

        var clock = Singleton<TimeProvider>(services);
        Assert.Same(TimeProvider.System, clock.ImplementationInstance);
        Assert.NotNull(Singleton<IContractValidator<CreateWeatherForecastCommand>>(services).ImplementationFactory);
        Assert.IsType<UpdateWeatherForecastCommandValidator>(
            Singleton<IContractValidator<UpdateWeatherForecastCommand>>(services).ImplementationInstance);
        Assert.IsType<DeleteWeatherForecastCommandValidator>(
            Singleton<IContractValidator<DeleteWeatherForecastCommand>>(services).ImplementationInstance);
        Assert.IsType<GetWeatherForecastQueryValidator>(
            Singleton<IContractValidator<GetWeatherForecastQuery>>(services).ImplementationInstance);
        AssertScoped<IWeatherForecastRepository, WeatherForecastRepository>(services);
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IJobScheduler));
    }

    [Fact]
    public void WeatherModulePreservesAnExplicitClock()
    {
        var clock = new FakeTimeProvider();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);

        services.AddWeatherModule(new ConfigurationBuilder().Build());

        Assert.Same(clock, Singleton<TimeProvider>(services).ImplementationInstance);
    }

    [Fact]
    public void WeatherModuleRegistersBothQueryResiliencePolicies()
    {
        var configuration = new ConfigurationBuilder().Build();
        var expected = new ServiceCollection();
        expected.AddMediatorResilience<GetWeatherForecastQuery>(configuration);
        expected.AddMediatorResilience<GetWeatherForecastByIdQuery>(configuration);
        var services = new ServiceCollection();
        services.AddWeatherModule(configuration);

        Assert.NotEmpty(expected);
        foreach (var descriptor in expected)
        {
            Assert.Contains(services, actual => actual.ServiceType == descriptor.ServiceType &&
                Equals(actual.ServiceKey, descriptor.ServiceKey) && actual.Lifetime == descriptor.Lifetime);
        }
    }

    [Fact]
    public void WeatherJobsRegisterScopedDescriptorsAndReturnTheCollection()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddWeatherModuleJobs());

        AssertScoped<WeatherForecastJobs, WeatherForecastJobs>(services);
        AssertScoped<IJobScheduler, WeatherJobScheduler>(services);
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IWeatherForecastRepository));
    }

    [Fact]
    public void WeatherModuleRejectsNullServices()
    {
        var configuration = new ConfigurationBuilder().Build();
        var error = Assert.Throws<ArgumentNullException>(
            () => WeatherModuleExtensions.AddWeatherModule(null!, configuration));
        Assert.Equal("services", error.ParamName);
    }

    [Fact]
    public void WeatherModuleRejectsNullConfigurationBeforeRegistration()
    {
        var services = new ServiceCollection();
        var error = Assert.Throws<ArgumentNullException>(() => services.AddWeatherModule(null!));
        Assert.Equal("configuration", error.ParamName);
        Assert.Empty(services);
    }

    [Fact]
    public void WeatherJobsRejectNullServices()
    {
        var error = Assert.Throws<ArgumentNullException>(
            () => WeatherModuleExtensions.AddWeatherModuleJobs(null!));
        Assert.Equal("services", error.ParamName);
    }

    private static ServiceDescriptor Singleton<T>(IServiceCollection services)
    {
        var descriptor = Assert.Single(services, item => item.ServiceType == typeof(T));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        return descriptor;
    }

    private static void AssertScoped<TService, TImplementation>(IServiceCollection services)
    {
        var descriptor = Assert.Single(services, item => item.ServiceType == typeof(TService));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Equal(typeof(TImplementation), descriptor.ImplementationType);
    }
}
