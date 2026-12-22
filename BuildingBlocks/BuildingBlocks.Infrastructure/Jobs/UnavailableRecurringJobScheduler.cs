using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Default scheduler used when no background job scheduler is configured; scheduling fails.</summary>
public sealed class UnavailableRecurringJobScheduler : IRecurringJobScheduler
{
    /// <inheritdoc />
    public void AddOrUpdate<TJob>(
        string jobId,
        Expression<Func<TJob, Task>> methodCall,
        string cronExpression) =>
        throw new InvalidOperationException("Background job processing is not configured.");
}
