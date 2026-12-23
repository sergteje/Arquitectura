using BuildingBlocks.Infrastructure.Behaviors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResulTus.Resilience;
using ResulTus.Resilience.DependencyInjection;

namespace BuildingBlocks.Infrastructure.DependencyInjection;

/// <summary>
/// Registers the mediator resilience policies configured from <c>Resilience:Mediator</c>.
/// </summary>
public static class MediatorResilienceServiceCollectionExtensions
{
    /// <summary>Registers the default fallback resilience policy for mediator requests.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddMediatorResilience(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        return services.AddResiliencePolicy(provider =>
            MediatorResiliencePolicy.Create(provider, configuration, "default"));
    }

    /// <summary>Registers a keyed resilience policy for one mediator request type.</summary>
    /// <typeparam name="TRequest">The request type that owns the policy.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddMediatorResilience<TRequest>(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        return services.AddResiliencePolicy<TRequest>(provider =>
            MediatorResiliencePolicy.Create(provider, configuration, typeof(TRequest).Name));
    }
}
