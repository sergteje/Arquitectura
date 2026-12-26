using Modules.Auth.Contracts;
using ResulTus.Contracts;

namespace Modules.Auth.Features.Auth.Validators;

/// <summary>Validates the transport-derived authenticated identity.</summary>
public sealed class GetOwnSessionsQueryValidator : ContractValidator<GetOwnSessionsQuery>
{
    public GetOwnSessionsQueryValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("User identifier is required");
        RuleFor(x => x.CurrentSessionId).Must(value => value != Guid.Empty).WithMessage("Session identifier is required");
    }
}

/// <summary>Rejects invalid scope or incompatible target identifiers before persistence.</summary>
public sealed class RevokeOwnSessionsCommandValidator : ContractValidator<RevokeOwnSessionsCommand>
{
    public RevokeOwnSessionsCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("User identifier is required");
        RuleFor(x => x.CurrentSessionId).Must(value => value != Guid.Empty).WithMessage("Session identifier is required");
        RuleFor(x => x.Mode).Must(value => Enum.IsDefined(value)).WithMessage("Session revocation mode is invalid");
        RuleFor(x => x.TargetSessionId).Must((request, target) => request.Mode == SessionRevocationMode.Individual
            ? target is { } id && id != Guid.Empty
            : target is null).WithMessage("Session revocation target is invalid");
    }
}
