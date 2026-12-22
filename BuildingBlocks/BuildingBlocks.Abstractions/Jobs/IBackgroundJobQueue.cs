using System.Linq.Expressions;

namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Enqueues background work without coupling a module to a specific job scheduler.</summary>
public interface IBackgroundJobQueue
{
    /// <summary>Enqueues an asynchronous job method for immediate processing.</summary>
    /// <typeparam name="TJob">The job class type.</typeparam>
    /// <param name="methodCall">The job method call, for example <c>job =&gt; job.ExecuteAsync(args)</c>.</param>
    /// <returns>The background job identifier when the scheduler provides one; otherwise an empty string.</returns>
    string Enqueue<TJob>(Expression<Func<TJob, Task>> methodCall);
}
