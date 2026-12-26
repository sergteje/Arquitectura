using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Auth.Contracts;

/// <summary>Requests a reset link without revealing whether the address is registered.</summary>
public sealed record RequestPasswordReset(string Email)
{
    // Do not expose credentials or addresses through accidental record formatting.
    public override string ToString() => nameof(RequestPasswordReset);
}

/// <summary>Redeems a single-use reset token.</summary>
public sealed record ResetPasswordRequest(string Token, string NewPassword)
{
    // Do not expose credentials or addresses through accidental record formatting.
    public override string ToString() => nameof(ResetPasswordRequest);
}

/// <summary>Redeems an email verification token.</summary>
public sealed record VerifyEmailRequest(string Token)
{
    // Do not expose credentials or addresses through accidental record formatting.
    public override string ToString() => nameof(VerifyEmailRequest);
}

/// <summary>Requests a password reset for an email address.</summary>
public sealed record RequestPasswordResetCommand(RequestPasswordReset Request) : ICommand<Unit>;

/// <summary>Requests verification for the current authenticated session.</summary>
public sealed record RequestEmailVerificationCommand(int UserId, Guid SessionId) : ICommand<Unit>;

/// <summary>Completes password recovery.</summary>
public sealed record ResetPasswordCommand(ResetPasswordRequest Request) : ICommand<Unit>;

/// <summary>Confirms email ownership.</summary>
public sealed record VerifyEmailCommand(VerifyEmailRequest Request) : ICommand<Unit>;
