using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

public sealed record TransitionLabRequestBody(string? Version);
public sealed record LabRequestTransitionDto(string OrganizationId, string RequestId, string State,
    string Version, DateTimeOffset TransitionedAtUtc);
public sealed record TransitionLabRequestCommand(long OrganizationId, long RequestId, string? Action,
    string? IdempotencyKey, TransitionLabRequestBody Body) : ICommand<LabRequestTransitionDto>;

// A private server-to-repository snapshot, never an HTTP projection. It contains no subject,
// Notes, custom fields, lines, or client-supplied identity.
public sealed record LabRequestTransitionSnapshot(long OrganizationId, long RequestId, int CreatedByUserId,
    int? SubmittedByUserId, string State, string Version);

public sealed record LabRequestTransitionPlan(string Operation, string RequiredPermission,
    string RequiredState, string TargetState, bool RequiresSeparation);

// User-visible history is a safe event projection, never the full functional audit.
public sealed record LabRequestHistoryItem(string Action, string? PreviousState, string State, DateTimeOffset OccurredAtUtc);
public sealed record LabRequestHistoryPage(List<LabRequestHistoryItem> Items, long TotalCount, int Page, int PageSize);
public sealed record GetLabRequestHistoryQuery(long OrganizationId, long RequestId, int Page, int PageSize) : IQuery<LabRequestHistoryPage>;
