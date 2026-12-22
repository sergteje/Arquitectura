namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Serializable payload carried by the Hangfire job lifecycle email job.</summary>
/// <param name="JobId">The Hangfire job identifier.</param>
/// <param name="JobType">The full name of the job type.</param>
/// <param name="Method">The job method name.</param>
/// <param name="Queue">The queue that processed the job.</param>
/// <param name="Outcome">The terminal outcome name.</param>
/// <param name="OccurredAt">When the terminal state was recorded.</param>
/// <param name="DurationMilliseconds">The succeeded execution duration in milliseconds, when available.</param>
/// <param name="ExceptionType">The failed exception type name, when available.</param>
/// <param name="OccurrenceCount">Occurrences since the previous alert in this window.</param>
public sealed record JobLifecycleEmail(
    string JobId,
    string JobType,
    string Method,
    string Queue,
    string Outcome,
    DateTimeOffset OccurredAt,
    long? DurationMilliseconds,
    string? ExceptionType,
    int OccurrenceCount);
