using Hangfire;
using Hangfire.States;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>
/// Hangfire-backed implementation of <see cref="IHangfireJobsService"/>. Reads go through
/// <see cref="IHangfireJobsStore"/>; writes go through Hangfire's recurring manager and background
/// job client.
/// </summary>
/// <param name="store">The read-only jobs store.</param>
/// <param name="recurringJobManager">The recurring job manager.</param>
/// <param name="backgroundJobClient">The background job client used for state changes.</param>
public sealed class HangfireJobsService(
    IHangfireJobsStore store,
    IRecurringJobManager recurringJobManager,
    IBackgroundJobClient backgroundJobClient) : IHangfireJobsService
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public JobStatsDto GetStats() => store.GetStats();

    /// <inheritdoc />
    public IReadOnlyList<RecurringJobSummaryDto> GetRecurringJobs() => store.GetRecurringJobs();

    /// <inheritdoc />
    public bool TriggerRecurringJob(string id)
    {
        if (string.IsNullOrWhiteSpace(id)
            || !store.GetRecurringJobs().Any(job => string.Equals(job.Id, id, StringComparison.Ordinal)))
        {
            return false;
        }

        recurringJobManager.Trigger(id);
        return true;
    }

    /// <inheritdoc />
    public FailedJobsPageDto GetFailedJobs(int from, int count) => store.GetFailedJobs(from, count);

    /// <inheritdoc />
    public JobDetailsSummaryDto? GetJob(string jobId) =>
        JobIdRules.IsNumeric(jobId) ? store.GetJob(jobId) : null;

    /// <inheritdoc />
    public bool RetryJob(string jobId)
    {
        if (!JobIdRules.IsNumeric(jobId))
        {
            return false;
        }

        var details = store.GetJob(jobId);
        if (details is null)
        {
            return false;
        }

        var queue = string.IsNullOrWhiteSpace(details.Queue) ? "default" : details.Queue;
        return backgroundJobClient.ChangeState(
            jobId,
            new EnqueuedState(queue),
            "Retry requested via the jobs API");
    }

    /// <inheritdoc />
    public bool DeleteJob(string jobId)
    {
        if (!JobIdRules.IsNumeric(jobId))
        {
            return false;
        }

        return store.GetJob(jobId) is not null
               && backgroundJobClient.ChangeState(jobId, new DeletedState(), "Deleted via the jobs API");
    }
}

/// <summary>Jobs service registered when Hangfire storage is not configured.</summary>
public sealed class DisabledHangfireJobsService : IHangfireJobsService
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public JobStatsDto GetStats() => throw Unavailable();

    /// <inheritdoc />
    public IReadOnlyList<RecurringJobSummaryDto> GetRecurringJobs() => throw Unavailable();

    /// <inheritdoc />
    public bool TriggerRecurringJob(string id) => throw Unavailable();

    /// <inheritdoc />
    public FailedJobsPageDto GetFailedJobs(int from, int count) => throw Unavailable();

    /// <inheritdoc />
    public JobDetailsSummaryDto? GetJob(string jobId) => throw Unavailable();

    /// <inheritdoc />
    public bool RetryJob(string jobId) => throw Unavailable();

    /// <inheritdoc />
    public bool DeleteJob(string jobId) => throw Unavailable();

    private static InvalidOperationException Unavailable() =>
        new("Background job processing is not configured.");
}
