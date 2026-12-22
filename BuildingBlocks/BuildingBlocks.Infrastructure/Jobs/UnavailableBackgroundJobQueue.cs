using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Default queue used when no background job scheduler is configured; enqueueing fails.</summary>
public sealed class UnavailableBackgroundJobQueue : IBackgroundJobQueue
{
    /// <inheritdoc />
    public string Enqueue<TJob>(Expression<Func<TJob, Task>> methodCall) =>
        throw new InvalidOperationException("Background job processing is not configured.");
}
