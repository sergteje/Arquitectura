using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>
/// Failure alert queue over the shared background job abstraction. Honors the kill switch,
/// deduplicates per failure key and never throws into the request or logging path: a failed enqueue
/// is logged and dropped.
/// </summary>
/// <param name="options">The email notification options.</param>
/// <param name="deduplicator">The in-memory deduplicator.</param>
/// <param name="jobs">The shared background job queue.</param>
/// <param name="logger">The logger.</param>
public sealed class BackgroundJobFailureAlertQueue(
    IOptions<EmailNotificationOptions> options,
    IFailureAlertDeduplicator deduplicator,
    IBackgroundJobQueue jobs,
    ILogger<BackgroundJobFailureAlertQueue> logger) : IFailureAlertQueue
{
    /// <inheritdoc />
    public void Enqueue(FailureAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        try
        {
            var settings = options.Value;
            if (!settings.Enabled)
            {
                return;
            }

            if (!settings.IsEventEnabled(NotificationEventKind.FailureAlert))
            {
                return;
            }

            var window = TimeSpan.FromMinutes(Math.Max(1, settings.DeduplicationWindowMinutes));
            var decision = deduplicator.Register(FailureAlertDeduplicator.KeyFor(alert), window);
            if (!decision.ShouldSend)
            {
                logger.LogDebug(
                    "Suppressed duplicate failure alert {Code} (occurrence {OccurrenceCount}).",
                    alert.Code,
                    decision.OccurrenceCount);
                return;
            }

            var payload = new FailureAlertEmail(
                alert.Code,
                alert.Type.ToString(),
                alert.Source,
                alert.StackFrame,
                alert.Method,
                alert.Path,
                alert.UserId,
                alert.CorrelationId,
                alert.TraceId,
                alert.OccurredAt,
                decision.OccurrenceCount);

            jobs.Enqueue<SendFailureAlertJob>(job => job.ExecuteAsync(payload));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failure alert {Code} could not be enqueued.", alert.Code);
        }
    }
}
