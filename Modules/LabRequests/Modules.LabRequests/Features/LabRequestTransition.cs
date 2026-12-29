using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Extensions;
using ResulTus.Workflow;

namespace Modules.LabRequests.Features;

public static class LabRequestTransitionRules
{
    public const string Approve = "approve";
    public const string Reject = "reject";
    public const string Execute = "execute";

    public static bool IsAction(string? action) => action is Approve or Reject or Execute;

    public static Result<LabRequestTransitionPlan> Plan(string? action) => action switch
    {
        Approve => Result<LabRequestTransitionPlan>.Success(new(Approve, OrganizationPermissionCodes.ApproveRequests,
            "submitted", "approved", true)),
        Reject => Result<LabRequestTransitionPlan>.Success(new(Reject, OrganizationPermissionCodes.ApproveRequests,
            "submitted", "rejected", true)),
        Execute => Result<LabRequestTransitionPlan>.Success(new(Execute, OrganizationPermissionCodes.ExecuteRequests,
            "approved", "executed", false)),
        _ => Result<LabRequestTransitionPlan>.Failure(LabRequestErrors.Invalid())
    };

    public static bool IsHistoryAction(string? action) => action is "created" or "updated" or "submitted" or "approved" or "rejected" or "executed";

    public static bool IsState(string? state) => state is "draft" or "submitted" or "approved" or "rejected" or "executed";
}

public sealed class TransitionLabRequestValidator : ContractValidator<TransitionLabRequestCommand>
{
    public TransitionLabRequestValidator()
    {
        RuleFor(x => x.RequestId).GreaterThan(0);
        RuleFor(x => x.Action).NotNull().Must(LabRequestTransitionRules.IsAction);
        RuleFor(x => x.IdempotencyKey).NotNull().Must(LabRequestSubmissionRules.IsKey)
            .WithMessage("A 1–128 character ASCII idempotency key is required.");
        RuleFor(x => x.Body).NotNull();
        When(x => x.Body is not null, () =>
            RuleFor(x => x.Body.Version).NotNull().Must(LabRequestRules.IsVersion)
                .WithMessage("An exact 16-hex-character version is required."));
    }
}

/// <summary>In-process typed orchestration. Read-only preflight steps have no effect to compensate.
/// The final SQL unit of work is the only mutation authority and rechecks authorization, receipt,
/// state and version atomically. No external actions or retries are hidden in the workflow.</summary>
public sealed class TransitionLabRequestHandler : IRequestHandler<TransitionLabRequestCommand, LabRequestTransitionDto>
{
    private readonly ICurrentUser _currentUser;
    private readonly ILabRequestTransitionRepository _repository;
    private readonly Workflow<TransitionState> _workflow;

    public TransitionLabRequestHandler(ICurrentUser currentUser, ILabRequestTransitionRepository repository)
    {
        _currentUser = currentUser;
        _repository = repository;
        _workflow = WorkflowBuilder<TransitionState>.Create()
            .Then(Validate)
            .Then(LoadSnapshotAsync)
            .When(state => state.Plan!.RequiresSeparation, branch => branch.Then(RequireSeparation))
            .Then(CommitTransitionAsync)
            .Build();
    }

    public async ValueTask<Result<LabRequestTransitionDto, RequestError>> Handle(
        TransitionLabRequestCommand request, CancellationToken cancellationToken)
    {
        var actor = _currentUser.IsAuthenticated ? _currentUser.UserId : null;
        var completed = await _workflow.ExecuteWithActivityAsync(new TransitionState(actor, request), cancellationToken);
        return completed.Match(
            state => (state.Receipt is { } receipt
                ? Result<LabRequestTransitionDto>.Success(receipt)
                : Result<LabRequestTransitionDto>.Failure(CommonErrors.DatabaseError())).ToRequestResult(),
            failure => Result<LabRequestTransitionDto>.Failure(failure.Error).ToRequestResult());
    }

    private static Result<TransitionState> Validate(TransitionState state) =>
        Result<TransitionState>.Success(state)
            .Ensure(value => value.Actor is > 0, () => CommonErrors.AuthRequired())
            .Ensure(value => value.Request.OrganizationId > 0, () => LabRequestErrors.ScopeRequired())
            .Ensure(value => value.Request.RequestId > 0 && LabRequestSubmissionRules.IsKey(value.Request.IdempotencyKey)
                && LabRequestRules.IsVersion(value.Request.Body?.Version), () => LabRequestErrors.Invalid())
            .Bind(value => LabRequestTransitionRules.Plan(value.Request.Action).Map(plan => value with { Plan = plan }));

    private async Task<Result<TransitionState>> LoadSnapshotAsync(TransitionState state, CancellationToken token)
    {
        var request = state.Request;
        var loaded = await _repository.LoadAsync(state.Actor!.Value, request.OrganizationId, request.RequestId,
            state.Plan!.Operation, token);
        return loaded.Ensure(snapshot => snapshot is not null, () => CommonErrors.DatabaseError())
            .Map(snapshot => state with { Snapshot = snapshot });
    }

    private static Result<TransitionState> RequireSeparation(TransitionState state) =>
        // Do not reject an observed state/version here: transaction checks idempotent receipt before CAS.
        Result<TransitionState>.Success(state)
            .Ensure(value => value.Snapshot!.CreatedByUserId != value.Actor && value.Snapshot.SubmittedByUserId != value.Actor,
                () => LabRequestErrors.SeparationRequired());

    private async Task<Result<TransitionState>> CommitTransitionAsync(TransitionState state, CancellationToken token)
    {
        var request = state.Request;
        var outcome = await _repository.TransitionAsync(state.Actor!.Value, request.OrganizationId, request.RequestId,
            state.Plan!, request.IdempotencyKey!, Convert.FromHexString(request.Body!.Version!), token);
        return outcome.Map(receipt => state with { Receipt = receipt });
    }

    private sealed record TransitionState(int? Actor, TransitionLabRequestCommand Request,
        LabRequestTransitionPlan? Plan = null, LabRequestTransitionSnapshot? Snapshot = null,
        LabRequestTransitionDto? Receipt = null);
}
