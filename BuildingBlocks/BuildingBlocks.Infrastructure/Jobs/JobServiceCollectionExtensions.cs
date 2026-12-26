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
    public static IServiceCollection AddHangfireJobs(this IServiceCollection services) => AddHangfireJobs(services, null);

    /// <summary>Composes scheduler filters per service provider, with an optional host-specific filter.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="hostFilter">An optional factory for a filter provider belonging to this host.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddHangfireJobs(this IServiceCollection services,
        Func<IServiceProvider, IJobFilterProvider>? hostFilter)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Replace(ServiceDescriptor.Singleton<IBackgroundJobQueue, HangfireBackgroundJobQueue>());
        services.Replace(ServiceDescriptor.Singleton<IRecurringJobScheduler, HangfireRecurringJobScheduler>());

        // Hangfire resolves IJobFilterProvider from DI for clients, recurring jobs and workers.
        // Never mutate its process-global provider collection at host startup.
        services.Replace(ServiceDescriptor.Singleton<IJobFilterProvider>(provider =>
        {
            var filters = new List<IJobFilterProvider>
            {
                Hangfire.GlobalJobFilters.Filters,
                new JobFilterAttributeFilterProvider(),
                new BackgroundJobFilterProvider()
            };
            if (hostFilter is not null)
                filters.Add(hostFilter(provider));
            return new JobFilterProviderCollection(filters.ToArray());
        }));

        return services;
    }
}
