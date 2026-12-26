using BuildingBlocks.Abstractions.Mediator;
using Modules.Notifications.Contracts;
using ResulTus;

namespace Modules.Notifications.Features;

public sealed class ListOrganizationNotificationsHandler(OrganizationInbox inbox)
    : IRequestHandler<ListOrganizationNotificationsQuery, OrganizationNotificationPageDto>
{
    public async ValueTask<Result<OrganizationNotificationPageDto, RequestError>> Handle(
        ListOrganizationNotificationsQuery request, CancellationToken cancellationToken) =>
        (await inbox.ListAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class MarkOrganizationNotificationReadHandler(OrganizationInbox inbox)
    : IRequestHandler<MarkOrganizationNotificationReadCommand, bool>
{
    public async ValueTask<Result<bool, RequestError>> Handle(
        MarkOrganizationNotificationReadCommand request, CancellationToken cancellationToken) =>
        (await inbox.MarkReadAsync(request, cancellationToken)).ToRequestResult();
}
