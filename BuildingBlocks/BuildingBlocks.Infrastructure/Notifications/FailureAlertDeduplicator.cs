using BuildingBlocks.Abstractions.Notifications;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Result of registering a failure alert with the deduplicator.</summary>
/// <param name="ShouldSend">Whether the alert should be delivered now.</param>
/// <param name="OccurrenceCount">Occurrences since the previous delivered alert, including this one.</param>
public readonly record struct DeduplicationDecision(bool ShouldSend, int OccurrenceCount);

/// <summary>
/// In-memory deduplication keyed by error code plus the first stack frame (or source when no stack
/// frame is available). One instance per process; a multi-instance deployment needs a shared store.
/// </summary>
/// <param name="timeProvider">The clock used for window comparison.</param>
public sealed class FailureAlertDeduplicator(TimeProvider timeProvider)
{
    private const int PruneThreshold = 500;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Registers an alert and decides whether it should be sent.</summary>
    /// <param name="alert">The failure metadata.</param>
    /// <param name="window">The deduplication window.</param>
    /// <returns>The delivery decision and occurrence count.</returns>
    public DeduplicationDecision Register(FailureAlert alert, TimeSpan window)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var key = BuildKey(alert);
        var now = timeProvider.GetUtcNow();

        lock (_gate)
        {
            PruneExpired(now, window);

            if (_entries.TryGetValue(key, out var entry) && now - entry.LastSentAt < window)
            {
                entry.SuppressedCount++;
                return new DeduplicationDecision(false, entry.SuppressedCount + 1);
            }

            var occurrenceCount = (entry?.SuppressedCount ?? 0) + 1;
            _entries[key] = new Entry(now, 0);
            return new DeduplicationDecision(true, occurrenceCount);
        }
    }

    private static string BuildKey(FailureAlert alert) =>
        $"{alert.Code}|{(string.IsNullOrWhiteSpace(alert.StackFrame) ? alert.Source : alert.StackFrame)}";

    private void PruneExpired(DateTimeOffset now, TimeSpan window)
    {
        if (_entries.Count < PruneThreshold)
        {
            return;
        }

        var expired = _entries
            .Where(pair => now - pair.Value.LastSentAt >= window)
            .Select(pair => pair.Key)
            .ToList();
        foreach (var key in expired)
        {
            _entries.Remove(key);
        }
    }

    private sealed class Entry(DateTimeOffset lastSentAt, int suppressedCount)
    {
        public DateTimeOffset LastSentAt { get; } = lastSentAt;

        public int SuppressedCount { get; set; } = suppressedCount;
    }
}
