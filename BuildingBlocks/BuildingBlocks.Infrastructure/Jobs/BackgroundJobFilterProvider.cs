using System.Reflection;
using BuildingBlocks.Abstractions.Jobs;
using Hangfire;
using Hangfire.Common;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>
/// Translates the scheduler-neutral job attributes (<see cref="BackgroundJobRetryAttribute"/> and
/// <see cref="DisableConcurrentJobExecutionAttribute"/>) into Hangfire job filters.
/// </summary>
public sealed class BackgroundJobFilterProvider : IJobFilterProvider
{
    /// <inheritdoc />
    public IEnumerable<JobFilter> GetFilters(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);

        var method = job.Method;

        var retry = method.GetCustomAttribute<BackgroundJobRetryAttribute>(inherit: false);
        if (retry is not null)
        {
            yield return new JobFilter(
                new AutomaticRetryAttribute
                {
                    Attempts = retry.Attempts,
                    DelaysInSeconds = retry.DelaysInSeconds
                },
                JobFilterScope.Method,
                order: null);
        }

        var disableConcurrent = method.GetCustomAttribute<DisableConcurrentJobExecutionAttribute>(inherit: false);
        if (disableConcurrent is not null)
        {
            yield return new JobFilter(
                new DisableConcurrentExecutionAttribute(disableConcurrent.TimeoutInSeconds),
                JobFilterScope.Method,
                order: null);
        }
    }
}
