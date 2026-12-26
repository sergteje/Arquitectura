using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestRepository
{
    Task<Result<LabRequestPage>> ListAsync(int actorUserId, long organizationId, int page, int pageSize, CancellationToken token);
    Task<Result<LabRequestDto>> GetAsync(int actorUserId, long organizationId, long requestId, CancellationToken token);
    Task<Result<LabRequestDto>> SaveAsync(int actorUserId, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token);
}
