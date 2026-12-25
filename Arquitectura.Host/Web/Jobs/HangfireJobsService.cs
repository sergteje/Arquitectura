using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Hangfire;
using Hangfire.States;
using ResulTus;
using ResulTus.Validation;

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
    public Result<JobStatsDto, RequestError> GetStats() =>
        Result<JobStatsDto, RequestError>.Success(store.GetStats());

    /// <inheritdoc />
    public Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError> GetRecurringJobs() =>
        Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError>.Success(store.GetRecurringJobs());

    /// <inheritdoc />
    public Result<JobActionResponse, RequestError> TriggerRecurringJob(string id)
    {
        if (string.IsNullOrWhiteSpace(id)
            || !store.GetRecurringJobs().Any(job => string.Equals(job.Id, id, StringComparison.Ordinal)))
        {
            return Failure<JobActionResponse>(JobsErrors.RecurringJobNotFound(id));
        }

        recurringJobManager.Trigger(id);
        return Result<JobActionResponse, RequestError>.Success(new JobActionResponse(id, "Triggered"));
    }

    /// <inheritdoc />
    public Result<FailedJobsPageDto, RequestError> GetFailedJobs(int from, int count)
    {
        var validationErrors = JobQueryRules.ValidateFailedJobs(from, count);
        if (validationErrors is not null)
        {
            return Result<FailedJobsPageDto, RequestError>.Failure(
                new RequestError(CommonErrors.ValidationError(), validationErrors));
        }

        return Result<FailedJobsPageDto, RequestError>.Success(store.GetFailedJobs(from, count));
    }

    /// <inheritdoc />
    public Result<JobDetailsSummaryDto, RequestError> GetJob(string jobId)
    {
        var job = JobIdRules.IsNumeric(jobId) ? store.GetJob(jobId) : null;
        return job is null
            ? Failure<JobDetailsSummaryDto>(JobsErrors.JobNotFound(jobId))
            : Result<JobDetailsSummaryDto, RequestError>.Success(job);
    }

    /// <inheritdoc />
    public Result<JobActionResponse, RequestError> RetryJob(string jobId)
    {
        if (!JobIdRules.IsNumeric(jobId))
        {
            return Failure<JobActionResponse>(JobsErrors.JobNotFound(jobId));
        }

        var details = store.GetJob(jobId);
        if (details is null)
        {
            return Failure<JobActionResponse>(JobsErrors.JobNotFound(jobId));
        }

        var queue = string.IsNullOrWhiteSpace(details.Queue) ? "default" : details.Queue;
        var state = new EnqueuedState(queue) { Reason = "Retry requested via the jobs API" };
        return TryChangeState(jobId, details, state,
            new JobActionResponse(jobId, EnqueuedState.StateName));
    }

    /// <inheritdoc />
    public Result<Unit, RequestError> DeleteJob(string jobId)
    {
        var details = JobIdRules.IsNumeric(jobId) ? store.GetJob(jobId) : null;
        if (details is null)
        {
            return Failure<Unit>(JobsErrors.JobNotFound(jobId));
        }

        return TryChangeState(jobId, details,
            new DeletedState { Reason = "Deleted via the jobs API" }, Unit.Value);
    }

    private Result<T, RequestError> TryChangeState<T>(
        string jobId, JobDetailsSummaryDto details, IState target, T success)
    {
        // The third parameter is the expected current state, not the reason.
        // Never overwrite a concurrent transition or use null (unconditional change).
        if (!string.IsNullOrWhiteSpace(details.CurrentState)
            && backgroundJobClient.ChangeState(jobId, target, details.CurrentState))
        {
            return Result<T, RequestError>.Success(success);
        }

        return Failure<T>(store.GetJob(jobId) is null
            ? JobsErrors.JobNotFound(jobId)
            : JobsErrors.JobStateConflict(jobId));
    }

    private static Result<T, RequestError> Failure<T>(Error error) =>
        Result<T, RequestError>.Failure(RequestError.From(error));
}

/// <summary>Jobs service registered when Hangfire storage is not configured.</summary>
public sealed class DisabledHangfireJobsService : IHangfireJobsService
{
    /// <inheritdoc />
    public Result<JobStatsDto, RequestError> GetStats() => Failure<JobStatsDto>();

    /// <inheritdoc />
    public Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError> GetRecurringJobs() =>
        Failure<IReadOnlyList<RecurringJobSummaryDto>>();

    /// <inheritdoc />
    public Result<JobActionResponse, RequestError> TriggerRecurringJob(string id) =>
        Failure<JobActionResponse>();

    /// <inheritdoc />
    public Result<FailedJobsPageDto, RequestError> GetFailedJobs(int from, int count) =>
        Failure<FailedJobsPageDto>();

    /// <inheritdoc />
    public Result<JobDetailsSummaryDto, RequestError> GetJob(string jobId) =>
        Failure<JobDetailsSummaryDto>();

    /// <inheritdoc />
    public Result<JobActionResponse, RequestError> RetryJob(string jobId) => Failure<JobActionResponse>();

    /// <inheritdoc />
    public Result<Unit, RequestError> DeleteJob(string jobId) => Failure<Unit>();

    private static Result<T, RequestError> Failure<T>() =>
        Result<T, RequestError>.Failure(RequestError.From(JobsErrors.Unavailable()));
}
