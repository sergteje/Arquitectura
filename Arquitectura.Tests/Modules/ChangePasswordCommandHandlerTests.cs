using FluentAssertions;
using Moq;
using Modules.Auth.Contracts;
using Modules.Auth.Errors;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Persistence;
using Modules.Auth.Features.Auth;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class ChangePasswordCommandHandlerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangesOnlyVerifiedHash_AndRequiresAtomicCommit(bool changed)
    {
        var token = TestContext.Current.CancellationToken;
        var current = Guid.NewGuid().ToString();
        var replacement = Guid.NewGuid().ToString();
        var session = Guid.NewGuid();
        var hash = PasswordHasher.Hash(current);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetActiveSessionPasswordHashAsync(1, session, token))
            .ReturnsAsync(Result<string>.Success(hash));
        repository.Setup(r => r.ChangePasswordAsync(1, session, hash,
                It.Is<string>(newHash => newHash != hash && PasswordHasher.Verify(replacement, newHash)), token))
            .ReturnsAsync(Result<bool>.Success(changed));

        var result = await new ChangePasswordCommandHandler(repository.Object)
            .Handle(new ChangePasswordCommand(1, session, new(current, replacement)), token);

        if (changed) result.ShouldSucceed();
        else result.ShouldFail().Error.Code.Should().Be("AUTH_SESSION_STALE");
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectsWrongOrUnchangedPasswordWithoutWriting(bool same)
    {
        var token = TestContext.Current.CancellationToken;
        var current = Guid.NewGuid().ToString();
        var session = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetActiveSessionPasswordHashAsync(1, session, token))
            .ReturnsAsync(Result<string>.Success(PasswordHasher.Hash(current)));

        var result = await new ChangePasswordCommandHandler(repository.Object)
            .Handle(new ChangePasswordCommand(1, session, new(same ? current : Guid.NewGuid().ToString(),
                same ? current : Guid.NewGuid().ToString())), token);
        result.ShouldFail().Error.Code.Should().Be(same ? "AUTH_PASSWORD_UNCHANGED" : "AUTH_CURRENT_PASSWORD_INCORRECT");
        repository.VerifyAll();
    }

    [Fact]
    public async Task RejectsRevokedSessionWithoutVerifyingOrWritingPassword()
    {
        var token = TestContext.Current.CancellationToken;
        var session = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetActiveSessionPasswordHashAsync(1, session, token))
            .ReturnsAsync(Result<string>.Failure(AuthErrors.SessionStale()));
        var result = await new ChangePasswordCommandHandler(repository.Object)
            .Handle(new ChangePasswordCommand(1, session, new(Guid.NewGuid().ToString(), Guid.NewGuid().ToString())), token);
        result.ShouldFail().Error.Code.Should().Be("AUTH_SESSION_STALE");
        repository.VerifyAll();
    }

    [Fact]
    public async Task CancellationWhileAwaitingCurrentHash_NeverWritesPassword()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var token = cancellation.Token;
        var current = Guid.NewGuid().ToString("N");
        var replacement = Guid.NewGuid().ToString("N");
        var session = Guid.NewGuid();
        var hash = PasswordHasher.Hash(current);
        var pending = new TaskCompletionSource<Result<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetActiveSessionPasswordHashAsync(1, session, token)).Returns(pending.Task);

        var handling = new ChangePasswordCommandHandler(repository.Object)
            .Handle(new ChangePasswordCommand(1, session, new(current, replacement)), token).AsTask();
        Assert.False(handling.IsCompleted);
        cancellation.Cancel();
        pending.SetResult(Result<string>.Success(hash));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handling);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

}
