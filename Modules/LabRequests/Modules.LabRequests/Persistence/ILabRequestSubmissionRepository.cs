using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestSubmissionRepository
{
    Task<Result<LabRequestSubmissionDto>> SubmitAsync(int actorUserId, long organizationId, long requestId,
        string idempotencyKey, byte[] expectedVersion, CancellationToken token);
}
