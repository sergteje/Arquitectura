using Modules.Auth.Contracts;
using Modules.Auth.Services;
using ResulTus.Contracts;

namespace Modules.Auth.Features.Auth.Validators;

/// <summary>Validates the transport shape of an anonymous reset request.</summary>
public sealed class RequestPasswordResetCommandValidator : ContractValidator<RequestPasswordResetCommand>
{
    public RequestPasswordResetCommandValidator()
    {
        RuleFor(x => x.Request.Email)
            .NotEmpty().WithMessage("Email is required")
            .MaximumLength(255).WithMessage("Email cannot exceed 255 characters")
            .EmailAddress().WithMessage("Email must be a valid address");
    }
}

/// <summary>Validates the derived identity of an email verification request.</summary>
public sealed class RequestEmailVerificationCommandValidator : ContractValidator<RequestEmailVerificationCommand>
{
    public RequestEmailVerificationCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0).WithMessage("User identifier is required");
        RuleFor(x => x.SessionId).Must(value => value != Guid.Empty).WithMessage("Session identifier is required");
    }
}

/// <summary>Validates reset token shape and the existing password policy.</summary>
public sealed class ResetPasswordCommandValidator : ContractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(x => x.Request.Token)
            .NotEmpty().WithMessage("The account token is required")
            .Must(AccountToken.IsWellFormed).WithMessage("The account token is invalid");
        RuleFor(x => x.Request.NewPassword)
            .NotEmpty().WithMessage("New password is required")
            .MinimumLength(PasswordPolicy.MinimumLength).WithMessage(PasswordPolicy.MinimumLengthMessage);
    }
}

/// <summary>Validates a verification token without disclosing its contents.</summary>
public sealed class VerifyEmailCommandValidator : ContractValidator<VerifyEmailCommand>
{
    public VerifyEmailCommandValidator()
    {
        RuleFor(x => x.Request.Token)
            .NotEmpty().WithMessage("The account token is required")
            .Must(AccountToken.IsWellFormed).WithMessage("The account token is invalid");
    }
}
