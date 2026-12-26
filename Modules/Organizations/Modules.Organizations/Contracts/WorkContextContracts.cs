using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

public sealed record WorkBranchDto(string BranchId, string Name, bool CanUse);
public sealed record WorkCenterDto(string BranchId, string WorkCenterId, string Name);
public sealed record FiscalYearDto(string FiscalYearId, string Name, DateOnly StartsOn, DateOnly EndsOn);
public sealed record FiscalPeriodDto(string FiscalYearId, string PeriodId, string Name, DateOnly StartsOn, DateOnly EndsOn, bool IsClosed);
public sealed record WorkDraftDto(string RequestId, string Subject, string Version);
public sealed record WorkAssignmentDto(string RequestId, string BranchId, string WorkCenterId, string FiscalYearId, string PeriodId, DateOnly DocumentDate);
public sealed record WorkContextDto(List<WorkBranchDto> Branches, List<WorkCenterDto> Centers, List<FiscalYearDto> Years, List<FiscalPeriodDto> Periods, List<WorkDraftDto> Drafts, List<WorkAssignmentDto> Assignments);
public sealed record WorkContextMutation(string? Action, string? Name = null, string? BranchId = null, string? WorkCenterId = null,
    string? FiscalYearId = null, string? PeriodId = null, DateOnly? StartsOn = null, DateOnly? EndsOn = null,
    int? TargetUserId = null, string? RequestId = null, DateOnly? DocumentDate = null, string? ExpectedVersion = null);
public sealed record ReadWorkContextQuery(long OrganizationId) : IQuery<WorkContextDto>;
public sealed record MutateWorkContextCommand(long OrganizationId, WorkContextMutation Request) : ICommand<WorkContextDto>;
