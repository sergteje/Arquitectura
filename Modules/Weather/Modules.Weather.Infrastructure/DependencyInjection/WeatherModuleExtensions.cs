using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using Modules.Weather.Infrastructure.Jobs;
using Modules.Weather.Infrastructure.Persistence;
using Modules.Weather.Persistence;

namespace Modules.Weather.Infrastructure.DependencyInjection;

/// <summary>
/// Composition root for the Weather module.
/// </summary>
public static class WeatherModuleExtensions
{
    /// <summary>
    /// Registers the Weather module: handlers, validators, persistence and recurring jobs.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddWeatherModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services
            .AddContractRequestValidation<CreateWeatherForecastCommand, WeatherForecastDto>(
                provider => new CreateWeatherForecastCommandValidator(provider.GetRequiredService<TimeProvider>()))
            .AddContractRequestValidation<UpdateWeatherForecastCommand, WeatherForecastDto>(
                new UpdateWeatherForecastCommandValidator())
            .AddContractRequestValidation<DeleteWeatherForecastCommand, Unit>(
                new DeleteWeatherForecastCommandValidator())
            .AddContractRequestValidation<GetWeatherForecastQuery, PaginatedResponse<WeatherForecastDto>>(
                new GetWeatherForecastQueryValidator());

        services.AddScoped<IWeatherForecastRepository, WeatherForecastRepository>();
        services.AddMediatorResilience<GetWeatherForecastQuery>(configuration);
        services.AddMediatorResilience<GetWeatherForecastByIdQuery>(configuration);

        return services;
    }

    /// <summary>
    /// Registers the Weather module's recurring jobs. Call this only when background job processing
    /// is configured, because the scheduler depends on the registered <c>IRecurringJobScheduler</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddWeatherModuleJobs(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<WeatherForecastJobs>();
        services.AddScoped<IJobScheduler, WeatherJobScheduler>();

        return services;
    }
}
