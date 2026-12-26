namespace Arquitectura.Host.Web.Jobs;

/// <summary>Aggregate Hangfire counters and queue lengths.</summary>
/// <param name="Servers">Number of active Hangfire servers.</param>
/// <param name="Recurring">Number of recurring jobs.</param>
/// <param name="Enqueued">Number of enqueued jobs.</param>
/// <param name="Queues">Number of queues.</param>
/// <param name="Scheduled">Number of scheduled jobs.</param>
/// <param name="Processing">Number of jobs being processed.</param>
/// <param name="Succeeded">Number of succeeded jobs.</param>
/// <param name="Failed">Number of failed jobs.</param>
/// <param name="Deleted">Number of deleted jobs.</param>
/// <param name="QueueDetails">Per-queue lengths.</param>
public sealed record JobStatsDto(
    long Servers,
    long Recurring,
    long Enqueued,
    long Queues,
    long Scheduled,
    long Processing,
    long Succeeded,
    long Failed,
    long Deleted,
    IReadOnlyList<JobQueueDto> QueueDetails);

/// <summary>One Hangfire queue and its current length.</summary>
/// <param name="Name">The queue name.</param>
/// <param name="Length">The number of enqueued jobs.</param>
public sealed record JobQueueDto(string Name, long Length);

/// <summary>Recurring job summary without arguments or payloads.</summary>
/// <param name="Id">The recurring job identifier.</param>
/// <param name="Cron">The cron expression.</param>
/// <param name="Queue">The queue the job runs on.</param>
/// <param name="JobType">The full name of the job type.</param>
/// <param name="Method">The job method name.</param>
/// <param name="NextExecution">The next scheduled execution, if any.</param>
/// <param name="LastExecution">The last execution time, if any.</param>
/// <param name="LastJobId">The identifier of the last run, if any.</param>
/// <param name="LastJobState">The state of the last run, if any.</param>
/// <param name="Error">A fixed safe indication of a load or scheduling error, otherwise null. Internal details are not returned.</param>
/// <param name="TimeZoneId">The time zone used to evaluate the cron expression.</param>
/// <param name="Removed">Whether the recurring job is marked as removed.</param>
public sealed record RecurringJobSummaryDto(
    string Id,
    string? Cron,
    string? Queue,
    string? JobType,
    string? Method,
    DateTime? NextExecution,
    DateTime? LastExecution,
    string? LastJobId,
    string? LastJobState,
    string? Error,
    string? TimeZoneId,
    bool Removed);

/// <summary>Failed job summary without arguments, payloads or exception details.</summary>
/// <param name="JobId">The Hangfire job identifier.</param>
/// <param name="JobType">The full name of the job type.</param>
/// <param name="Method">The job method name.</param>
/// <param name="FailedAt">When the job failed.</param>
/// <param name="Reason">The state reason recorded by Hangfire.</param>
/// <param name="ExceptionType">The exception type name, when available.</param>
public sealed record FailedJobSummaryDto(
    string JobId,
    string? JobType,
    string? Method,
    DateTime? FailedAt,
    string? Reason,
    string? ExceptionType);

/// <summary>One page of failed jobs.</summary>
/// <param name="Total">Total number of failed jobs.</param>
/// <param name="From">Offset of the first item.</param>
/// <param name="Count">Requested page size.</param>
/// <param name="Items">Failed job summaries.</param>
public sealed record FailedJobsPageDto(
    long Total,
    int From,
    int Count,
    IReadOnlyList<FailedJobSummaryDto> Items);

/// <summary>One state transition in a job's history.</summary>
/// <param name="State">The state name.</param>
/// <param name="Reason">The optional state reason.</param>
/// <param name="CreatedAt">When the transition happened.</param>
public sealed record JobStateHistoryDto(string? State, string? Reason, DateTime CreatedAt);

/// <summary>Job details without arguments, payloads or exception details.</summary>
/// <param name="Id">The Hangfire job identifier.</param>
/// <param name="JobType">The full name of the job type.</param>
/// <param name="Method">The job method name.</param>
/// <param name="Queue">The queue the job runs on.</param>
/// <param name="CreatedAt">When the job was created.</param>
/// <param name="ExpireAt">When the job expires, if set.</param>
/// <param name="CurrentState">The latest recorded state.</param>
/// <param name="History">State history, newest first.</param>
public sealed record JobDetailsSummaryDto(
    string Id,
    string? JobType,
    string? Method,
    string? Queue,
    DateTime? CreatedAt,
    DateTime? ExpireAt,
    string? CurrentState,
    IReadOnlyList<JobStateHistoryDto> History);

/// <summary>Result of a job action (trigger, retry).</summary>
/// <param name="Id">The recurring job or job identifier.</param>
/// <param name="State">A short description of the resulting action.</param>
public sealed record JobActionResponse(string Id, string State);

/// <summary>Validation helpers for Hangfire job identifiers.</summary>
internal static class JobIdRules
{
    /// <summary>Hangfire SQL Server job identifiers are positive numeric strings.</summary>
    /// <param name="jobId">The candidate identifier.</param>
    /// <returns><c>true</c> when the identifier is a positive numeric job id.</returns>
    public static bool IsNumeric(string? jobId) =>
        long.TryParse(jobId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
        && value > 0;
}
