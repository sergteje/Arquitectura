using System.Diagnostics;

namespace Modules.LabRequests.Infrastructure.Persistence;

/// <summary>Server-generated mutation correlation, linked to telemetry only after persistence succeeds.</summary>
internal static class LabRequestCorrelation
{
    public static string Generate() => Guid.NewGuid().ToString("N");

    public static void SetEffective(string? correlation)
    {
        if (correlation is { Length: 32 } && Guid.TryParseExact(correlation, "N", out _))
            Activity.Current?.SetTag("lab.audit.correlation", correlation);
    }
}
