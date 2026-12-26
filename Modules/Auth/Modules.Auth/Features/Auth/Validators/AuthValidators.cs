using ResulTus.Contracts;
using Modules.Auth.Contracts;

namespace Modules.Auth.Features.Auth.Validators;

/// <summary>Validates <see cref="LoginCommand"/>.</summary>
public sealed class LoginCommandValidator : ContractValidator<LoginCommand>
{
    /// <summary>Initializes the validator.</summary>
    public LoginCommandValidator()
    {
        RuleFor(x => x.Request.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Email must be a valid address");

        RuleFor(x => x.Request.Password)
            .NotEmpty().WithMessage("Password is required");
    }
}

/// <summary>Validates <see cref="RegisterCommand"/>.</summary>
public sealed class RegisterCommandValidator : ContractValidator<RegisterCommand>
{
    /// <summary>Initializes the validator.</summary>
    public RegisterCommandValidator()
    {
        RuleFor(x => x.Request.Email)
            .NotEmpty().WithMessage("Email is required")
            .EmailAddress().WithMessage("Email must be a valid address");

        RuleFor(x => x.Request.Password)
            .NotEmpty().WithMessage("Password is required")
            .MinimumLength(PasswordPolicy.MinimumLength).WithMessage(PasswordPolicy.MinimumLengthMessage);

        RuleFor(x => x.Request.FirstName)
            .NotEmpty().WithMessage("First name is required")
            .MaximumLength(100).WithMessage("First name cannot exceed 100 characters");

        RuleFor(x => x.Request.LastName)
            .NotEmpty().WithMessage("Last name is required")
            .MaximumLength(100).WithMessage("Last name cannot exceed 100 characters");
    }
}

/// <summary>Validates <see cref="RefreshTokenCommand"/>.</summary>
public sealed class RefreshTokenCommandValidator : ContractValidator<RefreshTokenCommand>
{
    /// <summary>Initializes the validator.</summary>
    public RefreshTokenCommandValidator()
    {
        RuleFor(x => x.Request.RefreshToken)
            .NotEmpty().WithMessage("Refresh token is required");
    }
}

internal static class PasswordPolicy
{
    internal const int MinimumLength = 8;
    internal const string MinimumLengthMessage = "Password must be at least 8 characters";
}

/// <summary>Validates an authenticated password change using the registration password policy.</summary>
public sealed class ChangePasswordCommandValidator : ContractValidator<ChangePasswordCommand>
{
    /// <summary>Initializes the validator.</summary>
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.Request.CurrentPassword)
            .NotEmpty().WithMessage("Current password is required");

        RuleFor(x => x.Request.NewPassword)
            .NotEmpty().WithMessage("New password is required")
            .MinimumLength(PasswordPolicy.MinimumLength).WithMessage(PasswordPolicy.MinimumLengthMessage);
    }
}
