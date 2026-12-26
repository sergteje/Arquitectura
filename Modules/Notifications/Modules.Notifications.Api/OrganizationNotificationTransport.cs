using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Notifications.Contracts;

namespace Modules.Notifications.Api;

public static partial class NotificationsEndpoints
{
    public static IServiceCollection AddOrganizationNotificationTransport(this IServiceCollection services)
    {
        services.AddSignalR(options =>
        {
            options.EnableDetailedErrors = false;
            options.MaximumReceiveMessageSize = 1024;
            options.MaximumParallelInvocationsPerClient = 1;
        });
        services.AddScoped<INotificationWakePublisher, HubNotificationWakePublisher>();
        return services;
    }

    /// <summary>Refuse query bearer tokens even if an Authorization header is also present.</summary>
    public static IApplicationBuilder UseNoOrganizationNotificationQueryBearer(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(OrganizationNotificationsHub.Route)
                && context.Request.Query.ContainsKey("access_token"))
            {
                await Results.Problem(statusCode: StatusCodes.Status400BadRequest,
                    title: "Bearer token must be in the Authorization header.",
                    extensions: new Dictionary<string, object?> { ["code"] = "NOTIFICATION_INVALID" }).ExecuteAsync(context);
                return;
            }
            await next(context);
        });

    public static IEndpointRouteBuilder MapOrganizationNotificationTransport(this IEndpointRouteBuilder app)
    {
        // The official JS client can attach the bearer header on negotiate and long polling.
        // WebSocket/SSE query-string access tokens are intentionally unsupported.
        app.MapHub<OrganizationNotificationsHub>(OrganizationNotificationsHub.Route, options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.CloseOnAuthenticationExpiration = true;
        }).RequireAuthorization().RequireRateLimiting("read");
        return app;
    }
}
