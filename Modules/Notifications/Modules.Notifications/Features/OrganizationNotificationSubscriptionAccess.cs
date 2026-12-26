using Modules.Notifications.Contracts;
using Modules.Notifications.Errors;
using Modules.Notifications.Persistence;
using ResulTus;

namespace Modules.Notifications.Features;

public sealed class OrganizationNotificationSubscriptionAccess(IOrganizationNotificationRepository repository)
    : IOrganizationNotificationSubscriptionAccess
{
    public Task<Result<bool>> CheckScopeAsync(long organizationId, int actorUserId, CancellationToken token) =>
        organizationId <= 0 || actorUserId <= 0
            ? Task.FromResult(Result<bool>.Failure(OrganizationNotificationErrors.OrganizationNotAvailable()))
            : repository.CheckScopeAsync(organizationId, actorUserId, token);
}
