using BuildingBlocks.Abstractions.Jobs;
using Hangfire.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Composition helpers for the Hangfire-backed job abstractions.</summary>
public static class JobServiceCollectionExtensions
{
    /// <summary>
    /// Replaces the unavailable job defaults with the Hangfire-backed implementations and registers
    /// the filter provider that applies the scheduler-neutral job attributes.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddHangfireJobs(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Singleton<IBackgroundJobQueue, HangfireBackgroundJobQueue>());
        services.Replace(ServiceDescriptor.Singleton<IRecurringJobScheduler, HangfireRecurringJobScheduler>());

        if (!JobFilterProviders.Providers.OfType<BackgroundJobFilterProvider>().Any())
        {
            JobFilterProviders.Providers.Add(new BackgroundJobFilterProvider());
        }

        return services;
    }
}
