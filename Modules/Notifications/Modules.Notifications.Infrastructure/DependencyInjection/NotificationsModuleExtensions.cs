using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Modules.Notifications.Features;
using Modules.Notifications.Contracts;
using Modules.Notifications.Infrastructure.Persistence;
using Modules.Notifications.Infrastructure.Jobs;
using Modules.Notifications.Persistence;

namespace Modules.Notifications.Infrastructure.DependencyInjection;

public static class NotificationsModuleExtensions
{
    public static IServiceCollection AddOrganizationNotifications(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationNotificationRepository, OrganizationNotificationRepository>();
        services.AddScoped<OrganizationInbox>();
        services.AddScoped<IOrganizationNotificationSubscriptionAccess, OrganizationNotificationSubscriptionAccess>();
        services.AddScoped<ILabRequestOutboxConsumer, LabNotificationOutboxConsumer>();
        services.AddSingleton(new LabRequestOutboxConsumerRequirement(LabNotificationOutboxConsumer.ReceiverName));
        return services;
    }
}
