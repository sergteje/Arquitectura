using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>
/// Job lifecycle notification queue over the shared background job abstraction. Honors the kill
/// switch and per-event recipient configuration, digests repeated outcomes per window and never
/// throws into the Hangfire filter path: a failed enqueue is logged and dropped.
/// </summary>
/// <param name="options">The email notification options.</param>
/// <param name="deduplicator">The shared deduplication store.</param>
/// <param name="jobs">The shared background job queue.</param>
/// <param name="logger">The logger.</param>
public sealed class BackgroundJobJobLifecycleEventQueue(
    IOptions<EmailNotificationOptions> options,
    IFailureAlertDeduplicator deduplicator,
    IBackgroundJobQueue jobs,
    ILogger<BackgroundJobJobLifecycleEventQueue> logger) : IJobLifecycleEventQueue
{
    /// <inheritdoc />
    public void Enqueue(JobLifecycleEvent jobEvent)
    {
        ArgumentNullException.ThrowIfNull(jobEvent);

        try
        {
            var settings = options.Value;
            if (!settings.Enabled)
            {
                return;
            }

            var eventKind = jobEvent.Outcome == JobLifecycleOutcome.Succeeded
                ? NotificationEventKind.JobSucceeded
                : NotificationEventKind.JobFailed;
            if (!settings.IsEventEnabled(eventKind))
            {
                return;
            }

            var window = TimeSpan.FromMinutes(Math.Max(1, settings.JobEventWindowMinutes));
            var dedupKey = $"job|{jobEvent.JobType}|{jobEvent.Method}|{jobEvent.Outcome}";
            var decision = deduplicator.Register(dedupKey, window);
            if (!decision.ShouldSend)
            {
                logger.LogDebug(
                    "Suppressed duplicate job lifecycle event for {JobType}.{Method} ({Outcome}), occurrence {OccurrenceCount}.",
                    jobEvent.JobType,
                    jobEvent.Method,
                    jobEvent.Outcome,
                    decision.OccurrenceCount);
                return;
            }

            var payload = new JobLifecycleEmail(
                jobEvent.JobId,
                jobEvent.JobType,
                jobEvent.Method,
                jobEvent.Queue,
                jobEvent.Outcome.ToString(),
                jobEvent.OccurredAt,
                jobEvent.DurationMilliseconds,
                jobEvent.ExceptionType,
                decision.OccurrenceCount);

            jobs.Enqueue<SendJobLifecycleEventJob>(job => job.ExecuteAsync(payload));
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Job lifecycle notification for {JobType}.{Method} could not be enqueued.",
                jobEvent.JobType,
                jobEvent.Method);
        }
    }
}
