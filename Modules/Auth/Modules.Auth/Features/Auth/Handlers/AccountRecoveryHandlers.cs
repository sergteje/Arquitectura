using BuildingBlocks.Abstractions.Mediator;
using Modules.Auth.Contracts;
using Modules.Auth.Errors;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Auth.Features.Auth.Handlers;

/// <summary>Accepts anonymous reset requests without exposing account state.</summary>
public sealed class RequestPasswordResetCommandHandler(IAccountRecoveryRequests requests)
    : IRequestHandler<RequestPasswordResetCommand, Unit>
{
    public ValueTask<Result<Unit, RequestError>> Handle(RequestPasswordResetCommand request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        requests.RequestPasswordReset(request.Request.Email);
        return ValueTask.FromResult(Result.Success().ToUnitRequestResult());
    }
}

/// <summary>Accepts verification delivery requests for the signed session.</summary>
public sealed class RequestEmailVerificationCommandHandler(IAccountRecoveryRequests requests)
    : IRequestHandler<RequestEmailVerificationCommand, Unit>
{
    public ValueTask<Result<Unit, RequestError>> Handle(RequestEmailVerificationCommand request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        requests.RequestEmailVerification(request.UserId, request.SessionId);
        return ValueTask.FromResult(Result.Success().ToUnitRequestResult());
    }
}

/// <summary>Resets a password using a single-use, purpose-bound token and revokes refresh sessions.</summary>
public sealed class ResetPasswordCommandHandler(IUserRepository repository, IAccountRecoveryRequests requests)
    : IRequestHandler<ResetPasswordCommand, Unit>
{
    public async ValueTask<Result<Unit, RequestError>> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        if (!requests.Enabled)
            return Result.Failure(AuthErrors.AccountTokenInvalid()).ToUnitRequestResult();

        cancellationToken.ThrowIfCancellationRequested();
        var result = (await repository.ResetPasswordAsync(AccountToken.Hash(request.Request.Token),
                PasswordHasher.Hash(request.Request.NewPassword), cancellationToken))
            .Ensure(static changed => changed, AuthErrors.AccountTokenInvalid());
        return result.ToUnitResult().ToUnitRequestResult();
    }
}

/// <summary>Verifies email ownership without changing authentication policy for existing users.</summary>
public sealed class VerifyEmailCommandHandler(IUserRepository repository, IAccountRecoveryRequests requests)
    : IRequestHandler<VerifyEmailCommand, Unit>
{
    public async ValueTask<Result<Unit, RequestError>> Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
    {
        if (!requests.Enabled)
            return Result.Failure(AuthErrors.AccountTokenInvalid()).ToUnitRequestResult();

        cancellationToken.ThrowIfCancellationRequested();
        var result = (await repository.VerifyEmailAsync(AccountToken.Hash(request.Request.Token), cancellationToken))
            .Ensure(static verified => verified, AuthErrors.AccountTokenInvalid());
        return result.ToUnitResult().ToUnitRequestResult();
    }
}
