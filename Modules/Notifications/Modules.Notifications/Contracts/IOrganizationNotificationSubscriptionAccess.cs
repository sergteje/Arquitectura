using ResulTus;

namespace Modules.Notifications.Contracts;

/// <summary>Fresh permission read for the trusted transport adapter and committed recipient wake.
/// The caller binds the actor to its authenticated connection or the persisted receiver result;
/// this is never an ambient grant or a user-supplied recipient lookup.</summary>
public interface IOrganizationNotificationSubscriptionAccess
{
    Task<Result<bool>> CheckScopeAsync(long organizationId, int actorUserId, CancellationToken token);
}
