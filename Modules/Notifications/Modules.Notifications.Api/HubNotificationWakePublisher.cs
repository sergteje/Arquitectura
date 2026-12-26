using Microsoft.AspNetCore.SignalR;
using Modules.Notifications.Contracts;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Notifications.Api;

/// <summary>The committed inbox is authoritative; wake only if the recipient still has current grants.</summary>
public sealed class HubNotificationWakePublisher(IOrganizationNotificationSubscriptionAccess accessService,
    IHubContext<OrganizationNotificationsHub> hub) : INotificationWakePublisher
{
    public async Task<Result> WakeAsync(long organizationId, int recipientUserId, CancellationToken token)
    {
        var access = (await accessService.CheckScopeAsync(organizationId, recipientUserId, token))
            .Recover(error => error.Code is "ORGANIZATION_NOT_FOUND" or "ORGANIZATION_FORBIDDEN"
                ? Result<bool>.Success(false) // Revocation suppresses the optional wake only.
                : Result<bool>.Failure(error));

        return await access.Match(async allowed =>
        {
            if (allowed)
                await hub.Clients.Group(OrganizationNotificationsHub.GroupFor(organizationId, recipientUserId))
                    .SendCoreAsync(OrganizationNotificationsHub.WakeMethod, [], token);
            return Result.Success();
        }, error => Task.FromResult(Result.Failure(error)));
    }
}
