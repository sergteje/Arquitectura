using BuildingBlocks.Abstractions.Jobs;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestOutboxRepository
{
    Task<Result<List<LabRequestOutboxEvent>>> ClaimAsync(int batchSize, int leaseSeconds, CancellationToken token);
    Task<Result<bool>> RecordReceiptAsync(Guid eventId, Guid leaseId, CancellationToken token);
    Task<Result<bool>> CompleteAsync(Guid eventId, Guid leaseId, CancellationToken token);
    Task<Result<bool>> FailAsync(Guid eventId, Guid leaseId, CancellationToken token);
}
