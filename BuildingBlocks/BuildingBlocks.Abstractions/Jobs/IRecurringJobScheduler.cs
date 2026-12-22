using System.Linq.Expressions;

namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Registers recurring background jobs without coupling a module to a specific scheduler.</summary>
public interface IRecurringJobScheduler
{
    /// <summary>Adds or updates a recurring job.</summary>
    /// <typeparam name="TJob">The job class type.</typeparam>
    /// <param name="jobId">The stable recurring job identifier.</param>
    /// <param name="methodCall">The job method call, for example <c>job =&gt; job.RunAsync()</c>.</param>
    /// <param name="cronExpression">The cron expression that defines the schedule.</param>
    void AddOrUpdate<TJob>(string jobId, Expression<Func<TJob, Task>> methodCall, string cronExpression);
}
