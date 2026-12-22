namespace Arquitectura.Host.Web.Jobs;

/// <summary>Read-only queries over Hangfire storage, mapped to safe response DTOs.</summary>
public interface IHangfireJobsStore
{
    /// <summary>Reads aggregate counters and queue lengths.</summary>
    /// <returns>The stats snapshot.</returns>
    JobStatsDto GetStats();

    /// <summary>Lists recurring jobs.</summary>
    /// <returns>The recurring job summaries.</returns>
    IReadOnlyList<RecurringJobSummaryDto> GetRecurringJobs();

    /// <summary>Lists failed jobs.</summary>
    /// <param name="from">Zero-based offset.</param>
    /// <param name="count">Page size.</param>
    /// <returns>The failed jobs page.</returns>
    FailedJobsPageDto GetFailedJobs(int from, int count);

    /// <summary>Reads a job's state summary.</summary>
    /// <param name="jobId">A numeric Hangfire job identifier.</param>
    /// <returns>The job details, or <c>null</c> when the job does not exist.</returns>
    JobDetailsSummaryDto? GetJob(string jobId);
}
