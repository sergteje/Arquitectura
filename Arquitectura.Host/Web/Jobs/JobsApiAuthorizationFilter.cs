using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>
/// Restricts the jobs API outside Production to loopback requests. Production relies on the existing
/// <c>ApiKeyMiddleware</c> that already guards every non-exempt <c>/api</c> path.
/// </summary>
/// <param name="environment">The hosting environment.</param>
public sealed class JobsApiAuthorizationFilter(IHostEnvironment environment) : IEndpointFilter
{
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        if (!environment.IsProduction())
        {
            var remoteIp = context.HttpContext.Connection.RemoteIpAddress;
            if (remoteIp is null || !IPAddress.IsLoopback(remoteIp))
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Forbidden",
                    detail: "The jobs API is only available from the local machine outside Production.",
                    extensions: new Dictionary<string, object?> { ["code"] = "JOBS_API_FORBIDDEN" });
            }
        }

        return await next(context);
    }
}
