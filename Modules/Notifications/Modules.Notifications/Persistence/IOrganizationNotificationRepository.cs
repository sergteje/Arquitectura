using Modules.Notifications.Contracts;
using ResulTus;

namespace Modules.Notifications.Persistence;

public interface IOrganizationNotificationRepository
{
    Task<Result<NotificationConsumptionDto>> ConsumeRequestEventAsync(Guid eventId, Guid leaseId, CancellationToken token);
    Task<Result<OrganizationNotificationPageDto>> ListAsync(long organizationId, int actorUserId, long? beforeId, int limit, CancellationToken token);
    Task<Result<bool>> MarkReadAsync(long organizationId, int actorUserId, long notificationId, CancellationToken token);
    Task<Result<bool>> CheckScopeAsync(long organizationId, int actorUserId, CancellationToken token);
}
