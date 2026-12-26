using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

public sealed record LabRequestAuditItem(string AuditId, string RequestId, int ActorUserId, string Action,
    string? PreviousState, string State, int? PreviousLineCount, int LineCount, DateTimeOffset OccurredAtUtc);
public sealed record LabRequestAuditPage(List<LabRequestAuditItem> Items, long TotalCount, int Page, int PageSize);
public sealed record ListLabRequestAuditQuery(long OrganizationId, long? RequestId, int? ActorUserId,
    string? Action, int Page, int PageSize) : IQuery<LabRequestAuditPage>;
