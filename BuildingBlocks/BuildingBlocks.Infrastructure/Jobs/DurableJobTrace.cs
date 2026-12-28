using System.Diagnostics;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Minimal W3C origin metadata for durable background jobs; never persists baggage or trace state.</summary>
public static class DurableJobTrace
{
    public const string SourceName = "Arquitectura.BackgroundJobs";
    public static readonly ActivitySource Source = new(SourceName);

    // Activity.Current can be the mediator, SQL adapter or another child. Persist the actual
    // locally-created incoming server span, not the client-supplied parent or a request header.
    public static string? CaptureServerTraceParent()
    {
        for (var activity = Activity.Current; activity is not null; activity = activity.Parent)
        {
            if (activity.Kind == ActivityKind.Server)
                return activity.IdFormat == ActivityIdFormat.W3C && TryRead(activity.Id, out _) ? activity.Id : null;
        }
        return null;
    }

    public static bool TryRead(string? traceParent, out ActivityContext context)
    {
        context = default;
        if (traceParent is not { Length: 55 } || !traceParent.StartsWith("00-", StringComparison.Ordinal)
            || traceParent[35] != '-' || traceParent[52] != '-')
            return false;
        for (var index = 3; index < traceParent.Length; index++)
        {
            if (index is 35 or 52)
                continue;
            if (traceParent[index] is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        }
        return ActivityContext.TryParse(traceParent, null, isRemote: true, out context)
            && context.TraceId != default && context.SpanId != default;
    }

    public static Activity? StartConsumer(string operation, string? traceParent)
    {
        // Caller temporarily clears ambient Activity.Current before starting a deliberately new root.
        var links = TryRead(traceParent, out var origin) ? new[] { new ActivityLink(origin) } : null;
        return Source.StartActivity(operation, ActivityKind.Consumer, parentContext: default, links: links);
    }
}
