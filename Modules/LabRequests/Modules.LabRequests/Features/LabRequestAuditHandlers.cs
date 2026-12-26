using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using ResulTus;
using ResulTus.Contracts;

namespace Modules.LabRequests.Features;

public static class LabRequestAuditRules
{
    public static bool IsValid(ListLabRequestAuditQuery query) =>
        query.Page is >= 1 and <= LabRequestRules.MaximumPage
        && query.PageSize is >= 1 and <= LabRequestRules.MaximumHistoryPageSize
        && query.RequestId is not <= 0 && query.ActorUserId is not <= 0
        && (query.Action is null || LabRequestTransitionRules.IsHistoryAction(query.Action));
}
public sealed class ListLabRequestAuditValidator : ContractValidator<ListLabRequestAuditQuery>
{
    public ListLabRequestAuditValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, LabRequestRules.MaximumPage);
        RuleFor(x => x.PageSize).InclusiveBetween(1, LabRequestRules.MaximumHistoryPageSize);
        RuleFor(x => x.RequestId).Must(value => value is not <= 0);
        RuleFor(x => x.ActorUserId).Must(value => value is not <= 0);
        RuleFor(x => x.Action).Must(value => value is null || LabRequestTransitionRules.IsHistoryAction(value));
    }
}
public sealed class ListLabRequestAuditHandler(LabRequestService service) : IRequestHandler<ListLabRequestAuditQuery, LabRequestAuditPage>
{
    public async ValueTask<Result<LabRequestAuditPage, RequestError>> Handle(ListLabRequestAuditQuery request, CancellationToken cancellationToken) =>
        (await service.ListAuditAsync(request, cancellationToken)).ToRequestResult();
}
