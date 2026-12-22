namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Prevents concurrent execution of the same background job method.</summary>
/// <param name="timeoutInSeconds">How long a run waits for the lock before giving up.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class DisableConcurrentJobExecutionAttribute(int timeoutInSeconds = 300) : Attribute
{
    /// <summary>Gets how long a run waits for the lock before giving up.</summary>
    public int TimeoutInSeconds { get; } = timeoutInSeconds;
}
