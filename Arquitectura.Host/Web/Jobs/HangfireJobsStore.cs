using Hangfire;
using Hangfire.Storage;

namespace Arquitectura.Host.Web.Jobs;

/// <summary>
/// Reads Hangfire storage and projects it into DTOs that never include job arguments,
/// invocation data, exception messages/details or state data.
/// </summary>
/// <param name="storage">The configured Hangfire storage.</param>
public sealed class HangfireJobsStore(JobStorage storage) : IHangfireJobsStore
{
    /// <inheritdoc />
    public JobStatsDto GetStats()
    {
        var monitoring = storage.GetMonitoringApi();
        var statistics = monitoring.GetStatistics();
        var queues = monitoring.Queues()
            .Select(queue => new JobQueueDto(queue.Name, queue.Length))
            .ToList();

        return new JobStatsDto(
            statistics.Servers,
            statistics.Recurring,
            statistics.Enqueued,
            statistics.Queues,
            statistics.Scheduled,
            statistics.Processing,
            statistics.Succeeded,
            statistics.Failed,
            statistics.Deleted,
            queues);
    }

    /// <inheritdoc />
    public IReadOnlyList<RecurringJobSummaryDto> GetRecurringJobs()
    {
        using var connection = storage.GetConnection();
        return connection.GetRecurringJobs()
            .Select(job => new RecurringJobSummaryDto(
                job.Id,
                job.Cron,
                job.Queue,
                job.Job?.Type?.FullName,
                job.Job?.Method?.Name,
                job.NextExecution,
                job.LastExecution,
                job.LastJobId,
                job.LastJobState,
                !string.IsNullOrEmpty(job.Error) || job.LoadException is not null
                    ? "Recurring job could not be loaded or scheduled."
                    : null,
                job.TimeZoneId,
                job.Removed))
            .ToList();
    }

    /// <inheritdoc />
    public FailedJobsPageDto GetFailedJobs(int from, int count)
    {
        var monitoring = storage.GetMonitoringApi();
        var failed = monitoring.FailedJobs(from, count);
        var items = new List<FailedJobSummaryDto>(failed.Count);

        for (var index = 0; index < failed.Count; index++)
        {
            var entry = failed[index];
            var job = entry.Value;
            items.Add(new FailedJobSummaryDto(
                entry.Key,
                job?.Job?.Type?.FullName,
                job?.Job?.Method?.Name,
                job?.FailedAt,
                job?.Reason,
                job?.ExceptionType));
        }

        return new FailedJobsPageDto(monitoring.FailedCount(), from, count, items);
    }

    /// <inheritdoc />
    public JobDetailsSummaryDto? GetJob(string jobId)
    {
        if (!JobIdRules.IsNumeric(jobId))
        {
            return null;
        }

        var details = storage.GetMonitoringApi().JobDetails(jobId);
        if (details is null)
        {
            return null;
        }

        var history = (details.History ?? [])
            .OrderByDescending(entry => entry.CreatedAt)
            .Select(entry => new JobStateHistoryDto(entry.StateName, entry.Reason, entry.CreatedAt))
            .ToList();

        // The current state in storage is authoritative. History timestamps can tie or
        // change concurrently; they are for display, not the optimistic transition guard.
        using var connection = storage.GetConnection();
        var currentState = connection.GetStateData(jobId)?.Name;

        return new JobDetailsSummaryDto(
            jobId,
            details.Job?.Type?.FullName,
            details.Job?.Method?.Name,
            details.Job?.Queue,
            details.CreatedAt,
            details.ExpireAt,
            currentState,
            history);
    }
}
