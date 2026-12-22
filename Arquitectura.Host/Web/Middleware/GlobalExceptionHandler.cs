using System.Diagnostics;
using System.Security.Claims;
using BuildingBlocks.Abstractions.Notifications;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using ResulTus;

namespace Arquitectura.Host.Web.Middleware;

/// <summary>
/// Converts unhandled exceptions into RFC 9457 problem details with the legacy status/title mapping.
/// </summary>
/// <remarks>
/// Request validation no longer reaches this handler: the mediator returns a failed
/// <c>Result&lt;TResponse, RequestError&gt;</c> and the endpoint renders it.
/// <para>
/// An exception the handler maps to a 4xx keeps its message, because that detail is deliberate API
/// feedback. The 500 fallback answers a fixed sentence: whatever the exception says reaches the log,
/// never the response body.
/// </para>
/// </remarks>
/// <param name="logger">The logger.</param>
/// <param name="alertQueue">The optional failure alert queue (a no-op default when notifications are not wired).</param>
public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IFailureAlertQueue? alertQueue = null) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        logger.LogError(exception, "An unhandled exception occurred: {Message}", exception.Message);

        var problemDetails = CreateProblemDetails(exception, httpContext.TraceIdentifier);

        if ((problemDetails.Status ?? StatusCodes.Status500InternalServerError) >= StatusCodes.Status500InternalServerError)
        {
            EnqueueAlert(httpContext, exception, problemDetails);
        }

        httpContext.Response.StatusCode = problemDetails.Status ?? StatusCodes.Status500InternalServerError;
        httpContext.Response.ContentType = "application/problem+json";

        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

        return true;
    }

    private void EnqueueAlert(HttpContext httpContext, Exception exception, ProblemDetails problemDetails)
    {
        var status = problemDetails.Status ?? StatusCodes.Status500InternalServerError;
        alertQueue?.Enqueue(new FailureAlert(
            Code: GetErrorCode(status),
            Type: ErrorType.Unexpected,
            Source: $"{httpContext.Request.Method} {httpContext.Request.Path}",
            StackFrame: FirstStackFrame(exception),
            Method: httpContext.Request.Method,
            Path: httpContext.Request.Path,
            UserId: int.TryParse(
                (httpContext.User.FindFirst("sub") ?? httpContext.User.FindFirst(ClaimTypes.NameIdentifier))?.Value,
                out var userId)
                ? userId
                : null,
            CorrelationId: httpContext.TraceIdentifier,
            TraceId: Activity.Current?.TraceId.ToString(),
            OccurredAt: DateTimeOffset.UtcNow));
    }

    private static string? FirstStackFrame(Exception exception) =>
        exception.StackTrace?
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

    private static ProblemDetails CreateProblemDetails(Exception exception, string traceId)
    {
        var statusCode = exception switch
        {
            ArgumentException => StatusCodes.Status400BadRequest,
            BadHttpRequestException => StatusCodes.Status400BadRequest,
            KeyNotFoundException => StatusCodes.Status404NotFound,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            InvalidOperationException => StatusCodes.Status409Conflict,
            ValidationException => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status500InternalServerError
        };

        var title = exception switch
        {
            ArgumentException => "Bad Request",
            BadHttpRequestException => "Bad Request",
            KeyNotFoundException => "Not Found",
            UnauthorizedAccessException => "Unauthorized",
            InvalidOperationException => "Conflict",
            ValidationException => "Validation Error",
            _ => "Internal Server Error"
        };

        var detail = exception switch
        {
            ValidationException validationException =>
                string.Join("; ", validationException.Errors.Select(error => error.ErrorMessage)),
            ArgumentException or BadHttpRequestException or KeyNotFoundException
                or UnauthorizedAccessException or InvalidOperationException => exception.Message,
            _ => "An unexpected error occurred."
        };

        return new ProblemDetails
        {
            Type = $"https://tools.ietf.org/html/rfc7231#section-6.{statusCode / 100 - 4}.{(statusCode % 100) / 10}",
            Title = title,
            Status = statusCode,
            Detail = detail,
            Extensions = { ["code"] = GetErrorCode(statusCode), ["traceId"] = traceId }
        };
    }

    private static string GetErrorCode(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "BAD_REQUEST",
        StatusCodes.Status401Unauthorized => "UNAUTHORIZED",
        StatusCodes.Status403Forbidden => "FORBIDDEN",
        StatusCodes.Status404NotFound => "NOT_FOUND",
        StatusCodes.Status409Conflict => "CONFLICT",
        StatusCodes.Status503ServiceUnavailable => "SERVICE_UNAVAILABLE",
        _ => "INTERNAL_ERROR"
    };
}
