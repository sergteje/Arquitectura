using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;

namespace Arquitectura.Tests.Integration;

internal sealed class OutboxTraceProbe : IDisposable
{
    private readonly ConcurrentDictionary<string,byte> serverIds=new();
    private readonly ActivityListener listener;

    public OutboxTraceProbe()
    {
        listener=new ActivityListener
        {
            ShouldListenTo=source=>source.Name=="Microsoft.AspNetCore",
            Sample=(ref ActivityCreationOptions<ActivityContext> _)=>ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId=(ref ActivityCreationOptions<string> _)=>ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted=activity=>
            {
                if(activity.Kind==ActivityKind.Server && activity.Id is { } id)
                    serverIds.TryAdd(id,0);
            }
        };
        ActivitySource.AddActivityListener(listener);
    }

    public bool IsObservedServer(string? traceParent)=>traceParent is not null && serverIds.ContainsKey(traceParent);

    public static string ResetClientOrigin(HttpClient client)
    {
        var parent=$"00-{ActivityTraceId.CreateRandom()}-{ActivitySpanId.CreateRandom()}-01";
        client.DefaultRequestHeaders.Remove("traceparent");
        client.DefaultRequestHeaders.TryAddWithoutValidation("traceparent",parent);
        return parent;
    }

    public void Dispose()=>listener.Dispose();
}
