using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;
using Hangfire;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Hangfire-backed <see cref="IRecurringJobScheduler"/>.</summary>
/// <param name="recurringJobManager">The Hangfire recurring job manager.</param>
public sealed class HangfireRecurringJobScheduler(IRecurringJobManager recurringJobManager) : IRecurringJobScheduler
{
    /// <inheritdoc />
    public void AddOrUpdate<TJob>(
        string jobId,
        Expression<Func<TJob, Task>> methodCall,
        string cronExpression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        ArgumentNullException.ThrowIfNull(methodCall);
        ArgumentException.ThrowIfNullOrWhiteSpace(cronExpression);

        recurringJobManager.AddOrUpdate<TJob>(jobId, methodCall, cronExpression);
    }
}
