namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Serializable payload carried by the Hangfire email job.</summary>
/// <param name="Code">The stable error code.</param>
/// <param name="Type">The error type name.</param>
/// <param name="Source">The request name or HTTP source.</param>
/// <param name="StackFrame">The first stack frame, when available.</param>
/// <param name="Method">The HTTP method, when available.</param>
/// <param name="Path">The HTTP path, when available.</param>
/// <param name="UserId">The authenticated user id, when available.</param>
/// <param name="CorrelationId">The correlation/trace identifier.</param>
/// <param name="TraceId">The distributed trace id.</param>
/// <param name="OccurredAt">When the failure was observed.</param>
/// <param name="OccurrenceCount">Occurrences since the previous alert in this window.</param>
public sealed record FailureAlertEmail(
    string Code,
    string Type,
    string Source,
    string? StackFrame,
    string? Method,
    string? Path,
    int? UserId,
    string? CorrelationId,
    string? TraceId,
    DateTimeOffset OccurredAt,
    int OccurrenceCount);
