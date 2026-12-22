using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Microsoft.Extensions.Logging;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>
/// Observes terminal Hangfire state transitions and publishes job lifecycle events without job
/// arguments, payloads, exception messages or stack traces. Methods marked with
/// <see cref="BackgroundJobEventExcludedAttribute"/> are ignored, including notification jobs.
/// </summary>
/// <param name="queue">The lifecycle event queue.</param>
/// <param name="logger">The logger.</param>
public sealed class JobLifecycleNotificationFilter(
    IJobLifecycleEventQueue queue,
    ILogger<JobLifecycleNotificationFilter> logger) : IApplyStateFilter
{
    /// <inheritdoc />
    public void OnStateApplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(context);

        try
        {
            var backgroundJob = context.BackgroundJob;
            var job = backgroundJob?.Job;
            if (backgroundJob is null
                || job is null
                || job.Method.IsDefined(typeof(BackgroundJobEventExcludedAttribute), inherit: false))
            {
                return;
            }

            var queueName = backgroundJob.ParametersSnapshot is { } parameters
                && parameters.TryGetValue("Queue", out var configuredQueue)
                && !string.IsNullOrWhiteSpace(configuredQueue)
                    ? configuredQueue
                    : "default";
            var jobType = job.Type?.FullName ?? "Unknown";

            var lifecycleEvent = context.NewState switch
            {
                SucceededState succeeded => new JobLifecycleEvent(
                    backgroundJob.Id,
                    jobType,
                    job.Method.Name,
                    queueName,
                    JobLifecycleOutcome.Succeeded,
                    ToUtc(succeeded.SucceededAt),
                    succeeded.PerformanceDuration,
                    null),
                FailedState failed => new JobLifecycleEvent(
                    backgroundJob.Id,
                    jobType,
                    job.Method.Name,
                    queueName,
                    JobLifecycleOutcome.Failed,
                    ToUtc(failed.FailedAt),
                    null,
                    failed.Exception?.GetType().FullName),
                _ => null
            };

            if (lifecycleEvent is not null)
            {
                queue.Enqueue(lifecycleEvent);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Background job lifecycle notification could not be published.");
        }
    }

    /// <inheritdoc />
    public void OnStateUnapplied(ApplyStateContext context, IWriteOnlyTransaction transaction)
    {
        // Only applied terminal transitions are observed.
    }

    private static DateTimeOffset ToUtc(DateTime value) =>
        new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}

/// <summary>Adds the lifecycle notification filter to every Hangfire job.</summary>
/// <param name="filter">The shared filter instance.</param>
public sealed class JobLifecycleNotificationFilterProvider(JobLifecycleNotificationFilter filter) : IJobFilterProvider
{
    /// <inheritdoc />
    public IEnumerable<JobFilter> GetFilters(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Method.IsDefined(typeof(BackgroundJobEventExcludedAttribute), inherit: false))
        {
            yield break;
        }

        yield return new JobFilter(filter, JobFilterScope.Global, order: null);
    }
}
