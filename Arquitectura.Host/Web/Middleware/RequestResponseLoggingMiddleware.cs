using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Arquitectura.Host.Web.Middleware;

/// <summary>
/// Logs selected development request and response bodies at <see cref="LogLevel.Debug"/>.
/// </summary>
/// <remarks>
/// Bodies are a local debugging aid, never an audit record. Outside Development, and for
/// authentication, organizations or machine traffic in any environment, no body is captured even at Debug.
/// Development body diagnostics omit raw query strings, mask recognized credential members and
/// omit non-JSON bodies. The audit trail continues independently with method, path and outcome.
/// </remarks>
/// <param name="next">The next middleware.</param>
/// <param name="environment">The hosting environment.</param>
/// <param name="logger">The logger.</param>
public sealed class RequestResponseLoggingMiddleware(
    RequestDelegate next,
    IHostEnvironment environment,
    ILogger<RequestResponseLoggingMiddleware> logger)
{
    /// <summary>Runs the middleware.</summary>
    /// <param name="context">The current HTTP context.</param>
    /// <returns>A task that completes when the request finishes.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!logger.IsEnabled(LogLevel.Debug)
            || !environment.IsDevelopment()
            || context.Request.Path.StartsWithSegments("/api/auth")
            || context.Request.Path.StartsWithSegments("/api/organizations")
            || context.Request.Path.StartsWithSegments("/api/jobs")
            || context.Request.Path.StartsWithSegments("/api/documents")
            || context.Request.Headers.ContainsKey("X-API-Key"))
        {
            await next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var requestBody = string.Empty;

        if (context.Request.Method != "GET" && context.Request.ContentLength > 0)
        {
            context.Request.EnableBuffering();
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
            requestBody = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;
        }

        var originalResponseBody = context.Response.Body;
        await using var memoryStream = new MemoryStream();
        context.Response.Body = memoryStream;

        try
        {
            await next(context);
        }
        finally
        {
            stopwatch.Stop();
            context.Response.Body = originalResponseBody;

            memoryStream.Position = 0;
            using var responseReader = new StreamReader(memoryStream, Encoding.UTF8, leaveOpen: true);
            var responseBody = await responseReader.ReadToEndAsync();

            LogRequestResponse(context, requestBody, responseBody, stopwatch.ElapsedMilliseconds);

            memoryStream.Position = 0;
            await memoryStream.CopyToAsync(originalResponseBody);
        }
    }

    private void LogRequestResponse(HttpContext context, string requestBody, string responseBody, long elapsedMs)
    {
        logger.LogDebug(
            "HTTP bodies {Method} {Path} -> {StatusCode} ({ElapsedMilliseconds}ms) | Request: {RequestBody} | Response: {ResponseBody}",
            context.Request.Method,
            context.Request.Path,
            context.Response.StatusCode,
            elapsedMs,
            LogBodyRedactor.Redact(requestBody),
            LogBodyRedactor.Redact(responseBody));
    }
}

/// <summary>Registration helper for <see cref="RequestResponseLoggingMiddleware"/>.</summary>
public static class RequestResponseLoggingMiddlewareExtensions
{
    /// <summary>Adds <see cref="RequestResponseLoggingMiddleware"/> to the pipeline.</summary>
    /// <param name="app">The application builder.</param>
    /// <returns>The same application builder.</returns>
    public static IApplicationBuilder UseRequestResponseLogging(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestResponseLoggingMiddleware>();
}
