using BuildingBlocks.Abstractions.Mediator;
using Modules.Auth.Contracts;
using Modules.Auth.Errors;
using Modules.Auth.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Auth.Features.Auth.Handlers;

/// <summary>Lists only the active sessions of the current signed user.</summary>
public sealed class GetOwnSessionsQueryHandler(IUserRepository repository) : IRequestHandler<GetOwnSessionsQuery, IReadOnlyList<OwnSessionDto>>
{
    public async ValueTask<Result<IReadOnlyList<OwnSessionDto>, RequestError>> Handle(
        GetOwnSessionsQuery request, CancellationToken cancellationToken)
    {
        var result = (await repository.GetOwnSessionsAsync(request.UserId, request.CurrentSessionId, cancellationToken))
            .Ensure(static sessions => sessions.Any(session => session.IsCurrent), AuthErrors.SessionStale());

        return result.ToRequestResult();
    }
}

/// <summary>Revokes only sessions owned by an active signed user.</summary>
public sealed class RevokeOwnSessionsCommandHandler(IUserRepository repository) : IRequestHandler<RevokeOwnSessionsCommand, Unit>
{
    public async ValueTask<Result<Unit, RequestError>> Handle(RevokeOwnSessionsCommand request, CancellationToken cancellationToken)
    {
        var result = (await repository.RevokeOwnSessionsAsync(request.UserId, request.CurrentSessionId, request.Mode,
                request.TargetSessionId, cancellationToken))
            .Bind(outcome => outcome switch
            {
                SessionRevocationOutcome.Success => Result.Success(),
                SessionRevocationOutcome.Stale => Result.Failure(AuthErrors.SessionStale()),
                SessionRevocationOutcome.TargetUnavailable => Result.Failure(AuthErrors.SessionUnavailable()),
                SessionRevocationOutcome.InvalidRequest => Result.Failure(AuthErrors.SessionRequestInvalid()),
                _ => Result.Failure(AuthErrors.SessionRevocationUnexpected())
            });

        return result.ToUnitRequestResult();
    }
}
