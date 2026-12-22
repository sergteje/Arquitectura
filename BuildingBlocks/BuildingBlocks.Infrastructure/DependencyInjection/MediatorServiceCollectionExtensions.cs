using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildingBlocks.Infrastructure.DependencyInjection;

/// <summary>
/// Composition helpers for the mediator adapter over the generated <c>ResulTus.Mediator</c>
/// dispatcher.
/// </summary>
public static class MediatorServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="ISender"/> adapter. The generated dispatcher and its closed
    /// handlers and pipeline behaviors are registered by <c>AddResulTusMediator()</c> in the
    /// composition root (<c>Arquitectura.Host</c>), where the source generator scans the module
    /// assemblies and the shared behaviors.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddMediator(this IServiceCollection services)
    {
        services.TryAddScoped<ISender, Sender>();

        return services;
    }
}
