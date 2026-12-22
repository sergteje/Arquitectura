using BuildingBlocks.Abstractions.Notifications;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Default no-op queue used when notifications are not wired by the host.</summary>
public sealed class NullFailureAlertQueue : IFailureAlertQueue
{
    /// <inheritdoc />
    public void Enqueue(FailureAlert alert)
    {
        // Intentionally empty: the host replaces this with the Hangfire-backed queue.
    }
}
