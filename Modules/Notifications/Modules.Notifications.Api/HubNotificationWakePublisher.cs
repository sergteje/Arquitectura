using Microsoft.AspNetCore.SignalR;
using Modules.Notifications.Contracts;
using ResulTus;

namespace Modules.Notifications.Api;

/// <summary>The committed inbox is authoritative; wake only if the recipient still has current grants.</summary>
public sealed class HubNotificationWakePublisher(IOrganizationNotificationSubscriptionAccess accessService,
    IHubContext<OrganizationNotificationsHub> hub) : INotificationWakePublisher
{
    public async Task<Result> WakeAsync(long organizationId, int recipientUserId, CancellationToken token)
    {
        var access = await accessService.CheckScopeAsync(organizationId, recipientUserId, token);
        if (!access.TryGetValue(out var allowed))
        {
            if (access.TryGetError(out var error) &&
                (error.Code == "ORGANIZATION_NOT_FOUND" ||
                 error.Code == "ORGANIZATION_FORBIDDEN"))
                return Result.Success(); // recipient revoked; the wake is intentionally suppressed
            return access.Match(_ => Result.Success(), Result.Failure);
        }

        if (allowed)
            await hub.Clients.Group(OrganizationNotificationsHub.GroupFor(organizationId, recipientUserId))
                .SendCoreAsync(OrganizationNotificationsHub.WakeMethod, [], token);
        return Result.Success();
    }
}
