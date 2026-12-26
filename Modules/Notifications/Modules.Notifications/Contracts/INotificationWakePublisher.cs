using ResulTus;

namespace Modules.Notifications.Contracts;

/// <summary>Best-effort wake only after committed inbox persistence; no event/resource payload or count.</summary>
public interface INotificationWakePublisher
{
    Task<Result> WakeAsync(long organizationId, int recipientUserId, CancellationToken token);
}
