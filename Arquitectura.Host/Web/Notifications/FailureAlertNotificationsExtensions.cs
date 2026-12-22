using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>Composition helpers for failure alert email notifications.</summary>
public static class FailureAlertNotificationsExtensions
{
    /// <summary>
    /// Binds <c>Notifications:Email</c> and registers the renderer, SMTP sender, deduplicator, job and
    /// the Hangfire-backed alert queue (replacing the no-op default).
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
        services.TryAddSingleton<FailureAlertDeduplicator>();
        services.TryAddSingleton<EmailTemplateRenderer>();
        services.TryAddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddScoped<SendFailureAlertJob>();
        services.Replace(ServiceDescriptor.Singleton<IFailureAlertQueue, BackgroundJobFailureAlertQueue>());

        return services;
    }
}
