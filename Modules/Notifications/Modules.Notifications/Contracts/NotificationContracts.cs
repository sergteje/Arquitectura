using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Notifications.Contracts;

// Decimal strings preserve SQL BIGINT above JavaScript safe integer range; no raw source event,
// actor information, Notes, job payloads or exception details are returned to clients.
public sealed record OrganizationNotificationDto(string NotificationId, string RequestId, string KindCode,
    DateTimeOffset OccurredAtUtc, bool IsRead);
public sealed record OrganizationNotificationPageDto(List<OrganizationNotificationDto> Items,
    string? NextBeforeId, string UnreadCount);
public sealed record ListOrganizationNotificationsQuery(long OrganizationId, string? BeforeId, int Limit)
    : IQuery<OrganizationNotificationPageDto>;
public sealed record MarkOrganizationNotificationReadCommand(long OrganizationId, string NotificationId) : ICommand<bool>;

// Trusted SQL receiver projection, never returned via the API or hub.
public sealed record NotificationConsumptionDto(bool Created, long? OrganizationId = null, int? RecipientUserId = null);
