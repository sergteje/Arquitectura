using FluentAssertions;
using Modules.Auth.Contracts;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class AccountRecoveryHandlerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetAndVerify_RejectDisabledOrConsumedTokens(bool enabled)
    {
        var ct = TestContext.Current.CancellationToken;
        var requests = new Mock<IAccountRecoveryRequests>(MockBehavior.Strict);
        requests.SetupGet(x => x.Enabled).Returns(enabled);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var token = AccountToken.Generate();
        if (enabled)
        {
            repository.Setup(x => x.ResetPasswordAsync(AccountToken.Hash(token), It.IsAny<string>(), ct))
                .ReturnsAsync(Result<bool>.Success(false));
            repository.Setup(x => x.VerifyEmailAsync(AccountToken.Hash(token), ct))
                .ReturnsAsync(Result<bool>.Success(false));
        }

        var reset = await new ResetPasswordCommandHandler(repository.Object, requests.Object)
            .Handle(new ResetPasswordCommand(new ResetPasswordRequest(token, Guid.NewGuid().ToString())), ct);
        var verify = await new VerifyEmailCommandHandler(repository.Object, requests.Object)
            .Handle(new VerifyEmailCommand(new VerifyEmailRequest(token)), ct);
        reset.ShouldFail().Error.Code.Should().Be("AUTH_ACCOUNT_TOKEN_INVALID");
        verify.ShouldFail().Error.Code.Should().Be("AUTH_ACCOUNT_TOKEN_INVALID");
        repository.VerifyAll();
    }

    [Fact]
    public void RecoveryContracts_DoNotFormatRawCredentials()
    {
        var token = AccountToken.Generate();
        var password = Guid.NewGuid().ToString();
        var email = $"fixture-{Guid.NewGuid():N}@example.invalid";
        Assert.False(new ResetPasswordCommand(new ResetPasswordRequest(token, password)).ToString().Contains(token, StringComparison.Ordinal));
        Assert.False(new ResetPasswordRequest(token, password).ToString().Contains(password, StringComparison.Ordinal));
        Assert.False(new VerifyEmailRequest(token).ToString().Contains(token, StringComparison.Ordinal));
        Assert.False(new RequestPasswordReset(email).ToString().Contains(email, StringComparison.Ordinal));
    }

    [Fact]
    public void AccountToken_IsRandomAndStrictlyValidatesTransportShape()
    {
        var first = AccountToken.Generate();
        var second = AccountToken.Generate();
        Assert.True(first != second && AccountToken.IsWellFormed(first) && AccountToken.IsWellFormed(second));
        Assert.False(AccountToken.IsWellFormed(null));
        Assert.False(AccountToken.IsWellFormed("short"));
        Assert.False(AccountToken.IsWellFormed(new string('G', 64)));
        Assert.False(AccountToken.IsWellFormed(new string('A', 63) + 'G')); // Every character must be hexadecimal.
        Assert.True(AccountToken.Hash(first) != first && AccountToken.Hash(first) != AccountToken.Hash(second));
    }

    [Fact]
    public async Task CancelledVerificationRequestNeverQueuesDelivery()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        var requests = new Mock<IAccountRecoveryRequests>(MockBehavior.Strict);
        var handler = new RequestEmailVerificationCommandHandler(requests.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await handler.Handle(new RequestEmailVerificationCommand(1, Guid.NewGuid()), cancellation.Token));
        requests.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CancelledVerifyEmailNeverConsumesVerifier()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        var requests = new Mock<IAccountRecoveryRequests>(MockBehavior.Strict);
        requests.SetupGet(x => x.Enabled).Returns(true);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var handler = new VerifyEmailCommandHandler(repository.Object, requests.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await handler.Handle(new VerifyEmailCommand(new VerifyEmailRequest(AccountToken.Generate())), cancellation.Token));
        requests.VerifyAll();
        requests.VerifyNoOtherCalls();
        repository.VerifyNoOtherCalls();
    }

}
