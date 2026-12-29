using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Arquitectura.Tests.Documents;

internal sealed class DocumentDurabilityLogger<T> : ILogger<T>
{
    public sealed record Entry(LogLevel Level, Exception? Exception, IReadOnlyDictionary<string, object?> Fields);

    public ConcurrentQueue<Entry> Entries { get; } = new();
    public TaskCompletionSource<Entry> Warning { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
        Exception? exception, Func<TState, Exception?, string> formatter)
    {
        var fields = state is IEnumerable<KeyValuePair<string, object?>> values
            ? values.ToDictionary(value => value.Key, value => value.Value)
            : new Dictionary<string, object?>();
        var entry = new Entry(logLevel, exception, fields);
        Entries.Enqueue(entry);
        if (logLevel == LogLevel.Warning)
            Warning.TrySetResult(entry);
    }
}
