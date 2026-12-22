namespace BuildingBlocks.Abstractions.Notifications;

/// <summary>Terminal outcome of a background job.</summary>
public enum JobLifecycleOutcome
{
    /// <summary>The job completed successfully.</summary>
    Succeeded,

    /// <summary>The job failed after its retry policy was exhausted.</summary>
    Failed
}

/// <summary>
/// Structured metadata for a background job lifecycle notification. Job arguments, payloads,
/// exception messages and stack traces are deliberately absent.
/// </summary>
/// <param name="JobId">The Hangfire job identifier.</param>
/// <param name="JobType">The full name of the job type.</param>
/// <param name="Method">The job method name.</param>
/// <param name="Queue">The queue that processed the job.</param>
/// <param name="Outcome">The terminal outcome.</param>
/// <param name="OccurredAt">When the terminal state was recorded.</param>
/// <param name="DurationMilliseconds">The succeeded execution duration in milliseconds, when available.</param>
/// <param name="ExceptionType">The failed exception type name, when available; never its message.</param>
public sealed record JobLifecycleEvent(
    string JobId,
    string JobType,
    string Method,
    string Queue,
    JobLifecycleOutcome Outcome,
    DateTimeOffset OccurredAt,
    long? DurationMilliseconds,
    string? ExceptionType);

/// <summary>Enqueues background job lifecycle notifications. Implementations never throw.</summary>
public interface IJobLifecycleEventQueue
{
    /// <summary>Enqueues the lifecycle event when notifications are enabled and the event is not suppressed.</summary>
    /// <param name="jobEvent">The job lifecycle metadata.</param>
    void Enqueue(JobLifecycleEvent jobEvent);
}
