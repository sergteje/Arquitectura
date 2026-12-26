using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Auth.Contracts;

/// <summary>Minimal own-session projection. The opaque identifier is required for individual revocation, not a credential.</summary>
public sealed record OwnSessionDto(Guid Id, DateTime ExpiresAt, bool IsCurrent)
{
    public override string ToString() => nameof(OwnSessionDto);
}

/// <summary>Lists active refresh sessions belonging to the authenticated user.</summary>
public sealed record GetOwnSessionsQuery(int UserId, Guid CurrentSessionId) : IQuery<IReadOnlyList<OwnSessionDto>>
{
    public override string ToString() => nameof(GetOwnSessionsQuery);
}

/// <summary>Target session for an individual revocation, carried in the redacted Auth request body.</summary>
public sealed record RevokeSessionRequest(Guid SessionId)
{
    public override string ToString() => nameof(RevokeSessionRequest);
}

/// <summary>Scope of an authenticated session revocation.</summary>
public enum SessionRevocationMode : byte
{
    /// <summary>A single own session identified by its opaque identifier.</summary>
    Individual = 1,
    /// <summary>All other own sessions; the current signed session is retained.</summary>
    Others = 2,
    /// <summary>All own sessions, including the current signed session.</summary>
    All = 3
}

/// <summary>Revokes the requested scope after rechecking the signed session and ownership.</summary>
public sealed record RevokeOwnSessionsCommand(int UserId, Guid CurrentSessionId, SessionRevocationMode Mode,
    Guid? TargetSessionId = null) : ICommand<Unit>
{
    public override string ToString() => nameof(RevokeOwnSessionsCommand);
}
