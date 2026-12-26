using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Modules.Notifications.Contracts;

namespace Modules.Notifications.Api;

public static partial class NotificationsEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/organizations/{organizationId:long}/notifications")
            .WithTags("Organization notifications")
            .RequireAuthorization().RequireRateLimiting("read");

        group.MapGet("/", async (long organizationId, string? beforeId, int? limit, ISender sender, CancellationToken token) =>
            (await sender.Send(new ListOrganizationNotificationsQuery(organizationId, beforeId, limit ?? 30), token)).ToHttpResult())
            .Produces<OrganizationNotificationPageDto>();
        group.MapPut("/{notificationId}/read", async (long organizationId, string notificationId, ISender sender, CancellationToken token) =>
            (await sender.Send(new MarkOrganizationNotificationReadCommand(organizationId, notificationId), token)).ToNoContentHttpResult())
            .RequireRateLimiting("write")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
