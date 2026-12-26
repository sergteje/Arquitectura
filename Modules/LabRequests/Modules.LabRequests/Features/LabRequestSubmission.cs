using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Contracts;

namespace Modules.LabRequests.Features;

public static class LabRequestSubmissionRules
{
    // Bounded, case-sensitive opaque keys. No whitespace, delimiter escaping or normalization.
    public const int MaximumKeyLength = 128;

    public static bool IsKey(string? key) => key is { Length: >= 1 and <= MaximumKeyLength }
        && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');
}

public sealed class SubmitLabRequestValidator : ContractValidator<SubmitLabRequestCommand>
{
    public SubmitLabRequestValidator()
    {
        RuleFor(x => x.RequestId).GreaterThan(0);
        RuleFor(x => x.IdempotencyKey).NotNull().Must(LabRequestSubmissionRules.IsKey)
            .WithMessage("A 1–128 character ASCII idempotency key is required.");
        RuleFor(x => x.Body).NotNull();
        When(x => x.Body is not null, () =>
            RuleFor(x => x.Body.Version).NotNull().Must(LabRequestRules.IsVersion)
                .WithMessage("An exact 16-hex-character version is required."));
    }
}

public sealed class SubmitLabRequestHandler(ICurrentUser currentUser, ILabRequestSubmissionRepository repository)
    : IRequestHandler<SubmitLabRequestCommand, LabRequestSubmissionDto>
{
    public async ValueTask<Result<LabRequestSubmissionDto, RequestError>> Handle(
        SubmitLabRequestCommand request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Result<LabRequestSubmissionDto>.Failure(CommonErrors.AuthRequired()).ToRequestResult();
        if (request.OrganizationId <= 0)
            return Result<LabRequestSubmissionDto>.Failure(LabRequestErrors.ScopeRequired()).ToRequestResult();
        if (request.RequestId <= 0 || !LabRequestSubmissionRules.IsKey(request.IdempotencyKey)
            || !LabRequestRules.IsVersion(request.Body?.Version))
            return Result<LabRequestSubmissionDto>.Failure(LabRequestErrors.Invalid()).ToRequestResult();

        var outcome = await repository.SubmitAsync(userId, request.OrganizationId, request.RequestId,
            request.IdempotencyKey!, Convert.FromHexString(request.Body!.Version!), cancellationToken);
        return outcome.ToRequestResult();
    }
}
