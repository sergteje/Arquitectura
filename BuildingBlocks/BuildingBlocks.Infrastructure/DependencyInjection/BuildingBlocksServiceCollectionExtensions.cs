using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Caching;
using BuildingBlocks.Infrastructure.Jobs;
using BuildingBlocks.Infrastructure.Notifications;
using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.DependencyInjection;

/// <summary>
/// Registers the shared technical infrastructure: mediator, Dapper connection factory, unit of work
/// and the Redis distributed cache. Background job hosting and web concerns belong to the host.
/// </summary>
public static class BuildingBlocksServiceCollectionExtensions
{
    /// <summary>
    /// Registers every shared technical service.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddBuildingBlocksInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("DefaultConnection") ?? string.Empty;

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.Configure<DatabaseOptions>(options => options.ConnectionString = connectionString);
        services.TryAddScoped<IDbConnectionFactory, DbConnectionFactory>();
        services.TryAddScoped<IUnitOfWorkFactory, UnitOfWorkFactory>();

        services.Configure<RedisOptions>(options =>
            configuration.GetSection(RedisOptions.SectionName).Bind(options));

        var redisConnection = configuration[$"{RedisOptions.SectionName}:Connection"] ?? "localhost:6379";

        services.TryAddSingleton<IConnectionMultiplexer>(_ =>
        {
            var configurationOptions = ConfigurationOptions.Parse(redisConnection);
            configurationOptions.AbortOnConnectFail = false;

            return ConnectionMultiplexer.Connect(configurationOptions);
        });

        services.TryAddScoped<IDistributedCacheService, RedisCacheService>();
        services.TryAddSingleton<IFailureAlertQueue, NullFailureAlertQueue>();
        services.TryAddSingleton<IJobLifecycleEventQueue, NullJobLifecycleEventQueue>();
        services.TryAddSingleton<IBackgroundJobQueue, UnavailableBackgroundJobQueue>();
        services.TryAddSingleton<IRecurringJobScheduler, UnavailableRecurringJobScheduler>();

        services.AddMediatorResilience(configuration);
        services.AddMediator();

        return services;
    }
}
