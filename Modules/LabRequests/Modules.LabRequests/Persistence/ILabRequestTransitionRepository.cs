using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestTransitionRepository
{
    Task<Result<LabRequestTransitionSnapshot>> LoadAsync(int actorUserId, long organizationId, long requestId,
        string operation, CancellationToken token);

    Task<Result<LabRequestTransitionDto>> TransitionAsync(int actorUserId, long organizationId, long requestId,
        LabRequestTransitionPlan plan, string idempotencyKey, byte[] expectedVersion, CancellationToken token);
}
