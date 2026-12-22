using System.Globalization;
using BuildingBlocks.Abstractions.Notifications;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Result of registering a failure alert with the deduplicator.</summary>
/// <param name="ShouldSend">Whether the alert should be delivered now.</param>
/// <param name="OccurrenceCount">Occurrences since the previous delivered alert, including this one.</param>
public readonly record struct DeduplicationDecision(bool ShouldSend, int OccurrenceCount);

/// <summary>Deduplication contract shared by failure alerts and job lifecycle notifications.</summary>
public interface IFailureAlertDeduplicator
{
    /// <summary>Registers an occurrence for a deduplication key and decides whether to send.</summary>
    /// <param name="key">The stable deduplication key.</param>
    /// <param name="window">The suppression window.</param>
    /// <returns>The delivery decision and occurrence count.</returns>
    DeduplicationDecision Register(string key, TimeSpan window);
}

/// <summary>
/// In-memory deduplication keyed by the event's stable key. One instance per process; enable
/// <see cref="EmailNotificationOptions.UseSharedDeduplication"/> with Redis for a multi-instance
/// deployment.
/// </summary>
/// <param name="timeProvider">The clock used for window comparison.</param>
public sealed class FailureAlertDeduplicator(TimeProvider timeProvider) : IFailureAlertDeduplicator
{
    private const int PruneThreshold = 500;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>Builds the stable deduplication key for a failure alert.</summary>
    /// <param name="alert">The failure metadata.</param>
    /// <returns>The key combining the code with the first stack frame or source.</returns>
    public static string KeyFor(FailureAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        return $"{alert.Code}|{(string.IsNullOrWhiteSpace(alert.StackFrame) ? alert.Source : alert.StackFrame)}";
    }

    /// <summary>Registers a failure alert and decides whether it should be sent.</summary>
    /// <param name="alert">The failure metadata.</param>
    /// <param name="window">The deduplication window.</param>
    /// <returns>The delivery decision and occurrence count.</returns>
    public DeduplicationDecision Register(FailureAlert alert, TimeSpan window) =>
        Register(KeyFor(alert), window);

    /// <inheritdoc />
    public DeduplicationDecision Register(string key, TimeSpan window)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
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

/// <summary>
/// Shared deduplication store backed by a Redis hash and an atomic Lua script. If Redis fails the
/// register call logs a warning and falls back to a local in-memory deduplicator so an alert is
/// still delivered and callers never see an exception.
/// </summary>
/// <param name="redis">The shared Redis connection.</param>
/// <param name="timeProvider">The clock used for window timestamps.</param>
/// <param name="logger">The logger.</param>
public sealed class RedisFailureAlertDeduplicator(
    IConnectionMultiplexer redis,
    TimeProvider timeProvider,
    ILogger<RedisFailureAlertDeduplicator> logger) : IFailureAlertDeduplicator
{
    /// <summary>The prefix applied to every shared deduplication key.</summary>
    public const string KeyPrefix = "arquitectura:notifications:dedup:";

    private const string RegisterScript = """
        local now = tonumber(ARGV[1])
        local window = tonumber(ARGV[2])
        local last = tonumber(redis.call('HGET', KEYS[1], 'last'))
        local suppressed = tonumber(redis.call('HGET', KEYS[1], 'suppressed')) or 0
        if last and now - last < window then
          suppressed = suppressed + 1
          redis.call('HSET', KEYS[1], 'suppressed', suppressed)
          redis.call('PEXPIRE', KEYS[1], (window * 2) - (now - last))
          return -(suppressed + 1)
        end
        local count = suppressed + 1
        redis.call('HSET', KEYS[1], 'last', now, 'suppressed', 0)
        redis.call('PEXPIRE', KEYS[1], window * 2)
        return count
        """;

    private readonly FailureAlertDeduplicator _fallback = new(timeProvider);

    /// <inheritdoc />
    public DeduplicationDecision Register(string key, TimeSpan window)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        try
        {
            var now = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
            var windowMilliseconds = Math.Max(1, (long)window.TotalMilliseconds);
            var result = redis.GetDatabase().ScriptEvaluate(
                RegisterScript,
                new RedisKey[] { KeyPrefix + key },
                new RedisValue[] { now, windowMilliseconds });

            var value = long.Parse(result.ToString(), CultureInfo.InvariantCulture);
            return value > 0
                ? new DeduplicationDecision(true, checked((int)value))
                : new DeduplicationDecision(false, checked((int)-value));
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Shared notification deduplication failed for {DedupKey}; using the in-memory store.",
                key);
            return _fallback.Register(key, window);
        }
    }
}
