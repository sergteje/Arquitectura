using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>Composition helpers for notification emails.</summary>
public static class FailureAlertNotificationsExtensions
{
    /// <summary>
    /// Binds <c>Notifications:Email</c> and registers the renderer, SMTP sender, deduplicator (shared
    /// Redis store when configured, in-memory otherwise), notification jobs and the Hangfire-backed
    /// failure and job lifecycle queues (replacing the no-op defaults).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddFailureAlertEmails(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<EmailNotificationOptions>(
            configuration.GetSection(EmailNotificationOptions.SectionName));
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.TryAddSingleton<EmailTemplateRenderer>();
        services.TryAddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<SendFailureAlertJob>();
        services.AddScoped<SendJobLifecycleEventJob>();

        if (configuration.GetValue<bool>($"{EmailNotificationOptions.SectionName}:UseSharedDeduplication"))
        {
            services.TryAddSingleton<IFailureAlertDeduplicator>(provider =>
                new RedisFailureAlertDeduplicator(
                    provider.GetRequiredService<IConnectionMultiplexer>(),
                    provider.GetRequiredService<TimeProvider>(),
                    provider.GetRequiredService<ILogger<RedisFailureAlertDeduplicator>>()));
        }
        else
        {
            services.TryAddSingleton<IFailureAlertDeduplicator, FailureAlertDeduplicator>();
        }

        services.Replace(ServiceDescriptor.Singleton<IFailureAlertQueue, BackgroundJobFailureAlertQueue>());
        services.Replace(ServiceDescriptor.Singleton<IJobLifecycleEventQueue, BackgroundJobJobLifecycleEventQueue>());

        return services;
    }
}
