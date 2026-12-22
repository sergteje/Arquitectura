namespace Arquitectura.Host.Web.Jobs;

/// <summary>Admin read/write operations over Hangfire job storage.</summary>
public interface IHangfireJobsService
{
    /// <summary>Gets a value indicating whether Hangfire storage is configured.</summary>
    bool IsAvailable { get; }

    /// <summary>Reads aggregate counters and queue lengths.</summary>
    /// <returns>The stats snapshot.</returns>
    JobStatsDto GetStats();

    /// <summary>Lists recurring jobs.</summary>
    /// <returns>The recurring job summaries.</returns>
    IReadOnlyList<RecurringJobSummaryDto> GetRecurringJobs();

    /// <summary>Triggers a recurring job immediately.</summary>
    /// <param name="id">The recurring job identifier.</param>
    /// <returns><c>true</c> when the recurring job exists and was triggered.</returns>
    bool TriggerRecurringJob(string id);

    /// <summary>Lists failed jobs.</summary>
    /// <param name="from">Zero-based offset.</param>
    /// <param name="count">Page size.</param>
    /// <returns>The failed jobs page.</returns>
    FailedJobsPageDto GetFailedJobs(int from, int count);

    /// <summary>Reads a job's state summary.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>The job details, or <c>null</c> when the job does not exist.</returns>
    JobDetailsSummaryDto? GetJob(string jobId);

    /// <summary>Retries a failed (or any) job by enqueuing it again.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns><c>true</c> when the job exists and changed state.</returns>
    bool RetryJob(string jobId);

    /// <summary>Deletes a job.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns><c>true</c> when the job exists and changed state.</returns>
    bool DeleteJob(string jobId);
}
