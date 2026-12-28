using ResulTus;

namespace BuildingBlocks.Abstractions.Jobs;

/// <summary>Minimal internal event projection; identifiers are database identities, not notification payloads.
/// Recipient is derived from the persisted request. A receiver must reload the source by EventId/LeaseId
/// and recheck its lease and current authorization before any user-visible delivery.</summary>
public sealed record LabRequestOutboxEvent(Guid EventId, long OrganizationId, int ActorUserId, int RecipientUserId,
    long RequestId, string EventType, string State, DateTimeOffset OccurredAtUtc, string CorrelationId,
    Guid LeaseId, DateTimeOffset LeaseUntilUtc, int AttemptCount, string? TraceParent = null);

/// <summary>Local durable receiver. Implementations must be idempotent on EventId and
/// validate the current lease in the same transaction as their own durable effect.</summary>
public interface ILabRequestOutboxConsumer
{
    string Name { get; }
    Task<Result> ConsumeAsync(LabRequestOutboxEvent source, CancellationToken cancellationToken);
}

/// <summary>Declared independently in composition to detect a missing required receiver before claiming work.
/// A newly enabled receiver handles eligible pending/future events; completed events are not replayed automatically.</summary>
public sealed record LabRequestOutboxConsumerRequirement(string Name);
