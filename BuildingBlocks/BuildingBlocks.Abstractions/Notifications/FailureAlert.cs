using ResulTus;

namespace BuildingBlocks.Abstractions.Notifications;

/// <summary>Structured metadata for an actionable failure alert.</summary>
/// <param name="Code">The stable error code.</param>
/// <param name="Type">The ResulTus error type.</param>
/// <param name="Source">The request name or HTTP source that observed the failure.</param>
/// <param name="StackFrame">The first stack frame when an exception was available.</param>
/// <param name="Method">The HTTP method, when observed from a request.</param>
/// <param name="Path">The HTTP path, when observed from a request.</param>
/// <param name="UserId">The authenticated user id, when available.</param>
/// <param name="CorrelationId">The request correlation/trace identifier.</param>
/// <param name="TraceId">The distributed trace id, when available.</param>
/// <param name="OccurredAt">When the failure was observed.</param>
public sealed record FailureAlert(
    string Code,
    ErrorType Type,
    string Source,
    string? StackFrame,
    string? Method,
    string? Path,
    int? UserId,
    string? CorrelationId,
    string? TraceId,
    DateTimeOffset OccurredAt);

/// <summary>Enqueues failure alerts for background delivery. Implementations never throw.</summary>
public interface IFailureAlertQueue
{
    /// <summary>Enqueues an alert when notifications are enabled and the alert is not suppressed.</summary>
    /// <param name="alert">The failure metadata.</param>
    void Enqueue(FailureAlert alert);
}
