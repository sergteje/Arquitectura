using BuildingBlocks.Abstractions.Jobs;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Infrastructure.Jobs;

/// <summary>Durable local receiver, never sends a notification or communicates externally.
/// SQL validates the source lease and deduplicates EventId.</summary>
public sealed class LabRequestLocalReceiptConsumer(ILabRequestOutboxRepository repository) : ILabRequestOutboxConsumer
{
    public const string ConsumerName = "lab-audit-local";
    public string Name => ConsumerName;

    public async Task<Result> ConsumeAsync(LabRequestOutboxEvent source, CancellationToken cancellationToken)
    {
        var recorded = await repository.RecordReceiptAsync(source.EventId, source.LeaseId, cancellationToken);
        return recorded.Match(valid => valid ? Result.Success() : Result.Failure(LabRequestOutboxErrors.LeaseLost()), Result.Failure);
    }
}
