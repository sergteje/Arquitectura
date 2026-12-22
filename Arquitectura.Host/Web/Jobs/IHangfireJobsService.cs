using BuildingBlocks.Abstractions.Mediator;
using ResulTus;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>Admin read/write operations over Hangfire job storage.</summary>
public interface IHangfireJobsService
{
    /// <summary>Reads aggregate counters and queue lengths.</summary>
    /// <returns>The stats snapshot or a request failure.</returns>
    Result<JobStatsDto, RequestError> GetStats();

    /// <summary>Lists recurring jobs.</summary>
    /// <returns>The recurring job summaries or a request failure.</returns>
    Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError> GetRecurringJobs();

    /// <summary>Triggers a recurring job immediately.</summary>
    /// <param name="id">The recurring job identifier.</param>
    /// <returns>The action response or a not-found/unavailable failure.</returns>
    Result<JobActionResponse, RequestError> TriggerRecurringJob(string id);

    /// <summary>Lists failed jobs.</summary>
    /// <param name="from">Zero-based offset.</param>
    /// <param name="count">Page size.</param>
    /// <returns>The failed jobs page or a request failure.</returns>
    Result<FailedJobsPageDto, RequestError> GetFailedJobs(int from, int count);

    /// <summary>Reads a job's state summary.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>The job details or a not-found/unavailable failure.</returns>
    Result<JobDetailsSummaryDto, RequestError> GetJob(string jobId);

    /// <summary>Retries a failed (or any) job by enqueuing it again.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>The action response or a not-found/unavailable failure.</returns>
    Result<JobActionResponse, RequestError> RetryJob(string jobId);

    /// <summary>Deletes a job.</summary>
    /// <param name="jobId">The Hangfire job identifier.</param>
    /// <returns>The unit result or a not-found/unavailable failure.</returns>
    Result<Unit, RequestError> DeleteJob(string jobId);
}
