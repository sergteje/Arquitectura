using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Modules.Notifications.Contracts;

namespace Modules.Notifications.Api;

/// <summary>
/// A subscription carries no data: every notification page is separately authorized over REST.
/// No subscription is implied by connecting or signing up and callers cannot name their own group.
/// </summary>
[Authorize]
public sealed class OrganizationNotificationsHub(IOrganizationNotificationSubscriptionAccess accessService) : Hub
{
    public const string Route = "/api/organizations/notifications-hub";
    public const string WakeMethod = "InboxChanged";
    private static readonly object SubscriptionKey = new();

    public async Task<NotificationSubscriptionResult> Subscribe(string organizationId)
    {
        // SignalR processes at most one client invocation at a time; don't retain an old group
        // after any attempted scope change (including denial).
        await RemoveSubscriptionAsync();
        if (Context.User?.Identity?.IsAuthenticated != true ||
            !int.TryParse(Context.User.FindFirstValue("sub") ?? Context.User.FindFirstValue(ClaimTypes.NameIdentifier),
                NumberStyles.None, CultureInfo.InvariantCulture, out var actor) || actor <= 0)
            return new(false, "AUTH_REQUIRED");

        if (!NotificationScopeId.TryParse(organizationId, out var org))
            return new(false, "ORGANIZATION_SCOPE_REQUIRED");

        var access = await accessService.CheckScopeAsync(org, actor, Context.ConnectionAborted);
        if (!access.TryGetValue(out var allowed) || !allowed)
            return new(false, access.TryGetError(out var error) ? error.Code : "ORGANIZATION_FORBIDDEN");

        var group = GroupFor(org, actor);
        try
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
            Context.Items[SubscriptionKey] = group;
        }
        catch
        {
            // A transport failure may have partially joined the group. Tear down the
            // connection rather than preserving ambiguous membership; never turn it into a grant.
            Context.Abort();
            throw;
        }
        return new(true, null);
    }

    public Task Unsubscribe() => RemoveSubscriptionAsync();

    private async Task RemoveSubscriptionAsync()
    {
        if (!Context.Items.TryGetValue(SubscriptionKey, out var value) || value is not string group) return;
        try
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
            Context.Items.Remove(SubscriptionKey);
        }
        catch
        {
            // Failed removal must not permit silently retaining two subscriptions.
            Context.Abort();
            throw;
        }
    }

    internal static string GroupFor(long organizationId, int userId) =>
        FormattableString.Invariant($"organization-inbox:{organizationId}:{userId}");
}

public sealed record NotificationSubscriptionResult(bool Ok, string? Code);
