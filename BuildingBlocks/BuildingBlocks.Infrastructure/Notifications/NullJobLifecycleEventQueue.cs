using BuildingBlocks.Abstractions.Notifications;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Default no-op queue used when job lifecycle notifications are not wired by the host.</summary>
public sealed class NullJobLifecycleEventQueue : IJobLifecycleEventQueue
{
    /// <inheritdoc />
    public void Enqueue(JobLifecycleEvent jobEvent)
    {
        // Intentionally empty: the host replaces this with the Hangfire-backed queue.
    }
}
