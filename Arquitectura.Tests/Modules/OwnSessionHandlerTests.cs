using FluentAssertions;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OwnSessionHandlerTests
{
    [Fact]
    public void SessionContracts_DoNotFormatOpaqueIdentifiers()
    {
        var current = Guid.NewGuid();
        var target = Guid.NewGuid();
        Assert.False(new OwnSessionDto(current, DateTime.UtcNow, true).ToString().Contains(current.ToString(), StringComparison.Ordinal));
        Assert.False(new GetOwnSessionsQuery(1, current).ToString().Contains(current.ToString(), StringComparison.Ordinal));
        Assert.False(new RevokeSessionRequest(target).ToString().Contains(target.ToString(), StringComparison.Ordinal));
        var command = new RevokeOwnSessionsCommand(1, current, SessionRevocationMode.Individual, target);
        Assert.False(command.ToString().Contains(current.ToString(), StringComparison.Ordinal)
            || command.ToString().Contains(target.ToString(), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task List_RequiresCurrentSignedSession(bool current)
    {
        var ct = TestContext.Current.CancellationToken;
        var sid = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        OwnSessionDto[] sessions = current ? [new(sid, DateTime.UtcNow.AddDays(1), true)] : [];
        repository.Setup(x => x.GetOwnSessionsAsync(1, sid, ct))
            .ReturnsAsync(Result<IReadOnlyList<OwnSessionDto>>.Success(sessions));

        var result = await new GetOwnSessionsQueryHandler(repository.Object).Handle(new GetOwnSessionsQuery(1, sid), ct);
        if (current) result.ShouldSucceed().Should().ContainSingle();
        else result.ShouldFail().Error.Code.Should().Be("AUTH_SESSION_STALE");
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(SessionRevocationOutcome.Success, null)]
    [InlineData(SessionRevocationOutcome.Stale, "AUTH_SESSION_STALE")]
    [InlineData(SessionRevocationOutcome.TargetUnavailable, "AUTH_SESSION_UNAVAILABLE")]
    [InlineData(SessionRevocationOutcome.InvalidRequest, "AUTH_SESSION_REQUEST_INVALID")]
    [InlineData((SessionRevocationOutcome)99, "AUTH_SESSION_REVOCATION_UNEXPECTED")]
    public async Task Revocation_MapsEveryPersistenceOutcomeWithoutThrowing(SessionRevocationOutcome outcome, string? code)
    {
        var ct = TestContext.Current.CancellationToken;
        var sid = Guid.NewGuid();
        var target = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(x => x.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.Individual, target, ct))
            .ReturnsAsync(Result<SessionRevocationOutcome>.Success(outcome));

        var result = await new RevokeOwnSessionsCommandHandler(repository.Object)
            .Handle(new RevokeOwnSessionsCommand(1, sid, SessionRevocationMode.Individual, target), ct);
        if (code is null) result.ShouldSucceed();
        else result.ShouldFail().Error.Code.Should().Be(code);
        repository.VerifyAll();
    }
}
