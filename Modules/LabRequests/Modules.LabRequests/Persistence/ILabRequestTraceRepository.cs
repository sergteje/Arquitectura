using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Persistence;

public interface ILabRequestTraceRepository
{
    Task<Result<LabRequestTraceDto>> ExecuteAsync(int actor,long organizationId,long requestId,string operation,
        long? otherId,string? kind,byte[]? version,byte[]? otherVersion,Guid? documentId,CancellationToken token);
}
