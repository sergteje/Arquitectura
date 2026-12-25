using System.Net;
using Arquitectura.Host.Web.Middleware;
using BuildingBlocks.AspNetCore;
using Microsoft.AspNetCore.Hosting;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>
/// Restricts the jobs API outside Production to loopback requests. Production requires an explicit machine credential verified by middleware.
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
                return JobsErrors.Forbidden().ToProblemHttpResult();
            }
        }

        if (environment.IsProduction()
            && !context.HttpContext.Items.ContainsKey(ApiKeyMiddleware.MachineCredentialVerified))
        {
            return JobsErrors.Forbidden().ToProblemHttpResult();
        }

        return await next(context);
    }
}
