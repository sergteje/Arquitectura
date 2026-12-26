using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public sealed record WorkContextOperation(string Action, string? Name, long? BranchId, long? WorkCenterId, long? FiscalYearId,
    long? PeriodId, DateOnly? StartsOn, DateOnly? EndsOn, int? TargetUserId, long? RequestId, DateOnly? DocumentDate, byte[]? ExpectedVersion);
public interface IWorkContextRepository
{
    Task<Result<WorkContextDto>> ExecuteAsync(long organizationId, int actorUserId, WorkContextOperation operation, CancellationToken token);
}
