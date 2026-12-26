using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestRepository
{
    Task<Result<LabRequestAuditPage>> ListAuditAsync(int actorUserId, ListLabRequestAuditQuery query, CancellationToken token);
    Task<Result<LabRequestPage>> ListAsync(int actorUserId, long organizationId, int page, int pageSize, CancellationToken token);
    Task<Result<LabRequestHistoryPage>> GetHistoryAsync(int actorUserId, long organizationId, long requestId, int page, int pageSize, CancellationToken token);
    Task<Result<LabRequestDto>> GetAsync(int actorUserId, long organizationId, long requestId, CancellationToken token);
    Task<Result<LabRequestDto>> SaveAsync(int actorUserId, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token);
    Task<Result<LabCustomFieldSchemaDto>> GetCustomFieldsAsync(int actorUserId, long organizationId, bool includeInactive,
        CancellationToken token);
    Task<Result<MutationLabCustomFieldDto>> SaveCustomFieldAsync(int actorUserId, long organizationId, long? fieldId,
        byte[] expectedSchemaVersion, SaveLabCustomFieldBody body, CancellationToken token);
}
