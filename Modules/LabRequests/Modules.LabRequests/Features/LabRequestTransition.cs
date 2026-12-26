using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Contracts;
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
        var completed = await _workflow.ExecuteAsync(new TransitionState(actor, request), cancellationToken);
        return completed.Match(
            state => (state.Receipt is { } receipt
                ? Result<LabRequestTransitionDto>.Success(receipt)
                : Result<LabRequestTransitionDto>.Failure(CommonErrors.DatabaseError())).ToRequestResult(),
            failure => Result<LabRequestTransitionDto>.Failure(failure.Error).ToRequestResult());
    }

    private static Result<TransitionState> Validate(TransitionState state)
    {
        if (state.Actor is null or <= 0)
            return Result<TransitionState>.Failure(CommonErrors.AuthRequired());
        var request = state.Request;
        if (request.OrganizationId <= 0)
            return Result<TransitionState>.Failure(LabRequestErrors.ScopeRequired());
        if (request.RequestId <= 0 || !LabRequestSubmissionRules.IsKey(request.IdempotencyKey)
            || !LabRequestRules.IsVersion(request.Body?.Version))
            return Result<TransitionState>.Failure(LabRequestErrors.Invalid());
        return LabRequestTransitionRules.Plan(request.Action).Match(
            plan => Result<TransitionState>.Success(state with { Plan = plan }),
            Result<TransitionState>.Failure);
    }

    private async Task<Result<TransitionState>> LoadSnapshotAsync(TransitionState state, CancellationToken token)
    {
        var request = state.Request;
        var loaded = await _repository.LoadAsync(state.Actor!.Value, request.OrganizationId, request.RequestId,
            state.Plan!.Operation, token);
        return loaded.Match(snapshot => snapshot is null
                ? Result<TransitionState>.Failure(CommonErrors.DatabaseError())
                : Result<TransitionState>.Success(state with { Snapshot = snapshot }),
            Result<TransitionState>.Failure);
    }

    private static Result<TransitionState> RequireSeparation(TransitionState state)
    {
        var snapshot = state.Snapshot!;
        if (snapshot.CreatedByUserId == state.Actor || snapshot.SubmittedByUserId == state.Actor)
            return Result<TransitionState>.Failure(LabRequestErrors.SeparationRequired());

        // The observed state/version can already have changed after a successful operation.
        // Do not reject it here: the transaction must check the idempotent receipt before CAS.
        // The plan determines the only allowed source/target pair for a *new* mutation.
        return Result<TransitionState>.Success(state);
    }

    private async Task<Result<TransitionState>> CommitTransitionAsync(TransitionState state, CancellationToken token)
    {
        var request = state.Request;
        var outcome = await _repository.TransitionAsync(state.Actor!.Value, request.OrganizationId, request.RequestId,
            state.Plan!, request.IdempotencyKey!, Convert.FromHexString(request.Body!.Version!), token);
        return outcome.Match(receipt => Result<TransitionState>.Success(state with { Receipt = receipt }),
            Result<TransitionState>.Failure);
    }

    private sealed record TransitionState(int? Actor, TransitionLabRequestCommand Request,
        LabRequestTransitionPlan? Plan = null, LabRequestTransitionSnapshot? Snapshot = null,
        LabRequestTransitionDto? Receipt = null);
}
