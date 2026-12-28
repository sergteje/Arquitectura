using System.Diagnostics;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Notifications;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Logging;

namespace BuildingBlocks.Infrastructure.Behaviors;

/// <summary>
/// Logs the outcome of every request.
/// </summary>
/// <remarks>
/// A successful request leaves one line at Information — the audit trail's. Its timing lives in the
/// mediator span and the duration histogram, so the handler detail stays at Debug. A failed request
/// adds exactly one line with its error code and a level derived from the error type.
/// </remarks>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type.</typeparam>
/// <param name="logger">The logger.</param>
/// <param name="alertQueue">The failure alert queue (a no-op default when notifications are not wired).</param>
/// <param name="timeProvider">The UTC clock used when reporting a failure alert.</param>
[ResulTus.Mediator.PipelineBehavior(20)]
public sealed class LoggingBehavior<TRequest, TResponse>(
    ILogger<LoggingBehavior<TRequest, TResponse>> logger,
    IFailureAlertQueue alertQueue,
    TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    // The ResulTus wrapper strips only library-owned error messages; other entries remain unchanged.
    private readonly ILogger _logger = logger.WithoutResultErrorMessages();

    /// <inheritdoc />
    public async ValueTask<Result<TResponse, RequestError>> Handle(
        TRequest request,
        ResulTus.Mediator.RequestHandlerDelegate<TRequest, Result<TResponse, RequestError>> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var stopwatch = Stopwatch.StartNew();

        _logger.LogDebug("Handling {RequestName}", requestName);

        try
        {
            var response = await next(request, cancellationToken);
            stopwatch.Stop();

            if (response.TryGetError(out var requestError) && requestError is not null)
            {
                // ResulTus.Logging 1.8.0 logs the typed mediator tier directly; the validation
                // payload stays in the original result and is reported by ValidationBehavior.
                _ = response.LogAll(
                    _logger,
                    static requestError => requestError.Error,
                    static error => error.Type is ErrorType.Unauthorized
                        or ErrorType.Forbidden
                        or ErrorType.NotFound
                        or ErrorType.Validation
                        ? LogLevel.Information
                        : LogLevel.Error);

                if (requestError.Error.Type is ErrorType.Failure
                    or ErrorType.Timeout
                    or ErrorType.Unexpected)
                {
                    alertQueue.Enqueue(new FailureAlert(
                        requestError.Error.Code,
                        requestError.Error.Type,
                        requestName,
                        StackFrame: null,
                        Method: null,
                        Path: null,
                        UserId: null,
                        CorrelationId: null,
                        TraceId: Activity.Current?.TraceId.ToString(),
                        OccurredAt: timeProvider.GetUtcNow()));
                }
            }
            else
            {
                _logger.LogDebug(
                    "Handled {RequestName} in {ElapsedMilliseconds}ms",
                    requestName,
                    stopwatch.ElapsedMilliseconds);
            }

            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Cancelled {RequestName}", requestName);
            throw;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            _logger.LogError(
                exception,
                "Failed {RequestName} after {ElapsedMilliseconds}ms",
                requestName,
                stopwatch.ElapsedMilliseconds);
            throw;
        }
    }
}
