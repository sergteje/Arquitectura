using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Modules.Auth.Contracts;
using Modules.Auth.Domain;
using Modules.Auth.Features.Auth;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class RegisterLogoutCommandHandlerTests
{
    private static FakeTimeProvider Clock() => new(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));

    [Fact]
    public void NewUser_StartsWithEmptyIdentityAndUnconfirmedActiveAccount()
    {
        var user = new User();

        user.Email.Should().BeEmpty();
        user.PasswordHash.Should().BeEmpty();
        user.FirstName.Should().BeEmpty();
        user.LastName.Should().BeEmpty();
        user.IsActive.Should().BeTrue();
        user.EmailConfirmed.Should().BeFalse();
        user.PhoneNumber.Should().BeNull();
        user.LastLoginAt.Should().BeNull();
    }

    [Fact]
    public void User_FullNameUsesCurrentFirstAndLastNames()
    {
        var user = new User { FirstName = "Fixture", LastName = "User" };

        user.FullName.Should().Be("Fixture User");
        user.LastName = "Updated";
        user.FullName.Should().Be("Fixture Updated");
    }

    [Fact]
    public async Task Register_ExistingEmailDoesNotCreateAccountOrIssueTokens()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = new RegisterRequest("duplicate@example.invalid", Guid.NewGuid().ToString("N"), "Fixture", "User");
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var tokens = new Mock<IJwtTokenService>(MockBehavior.Strict);
        repository.Setup(x => x.ExistsAsync(request.Email, ct)).ReturnsAsync(Result<bool>.Success(true));

        var result = await new RegisterCommandHandler(repository.Object, tokens.Object, Clock())
            .Handle(new RegisterCommand(request), ct);

        var error = result.ShouldFail().Error;
        error.Code.Should().Be("AUTH_EMAIL_EXISTS");
        error.Type.Should().Be(ErrorType.Conflict);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        tokens.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Register_PersistsIdentityAndOpaqueVerifierThenIssuesForSameSession()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = new RegisterRequest("new@example.invalid", Guid.NewGuid().ToString("N"), "Fixture", "User");
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        var tokens = new Mock<IJwtTokenService>(MockBehavior.Strict);
        var refresh = Guid.NewGuid().ToString("N");
        var access = Guid.NewGuid().ToString("N");
        var expectedHash = "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refresh)));
        var clock = Clock();
        var refreshExpiry = clock.GetUtcNow().UtcDateTime.AddDays(7);
        var accessExpiry = clock.GetUtcNow().UtcDateTime.AddMinutes(15);
        var created = new User { Id = 42, Email = request.Email, FirstName = request.FirstName, LastName = request.LastName,
            EmailConfirmed = true };
        User? persisted = null;
        var persistedSession = Guid.Empty;
        var persistedExpiry = default(DateTime);
        repository.Setup(x => x.ExistsAsync(request.Email, ct)).ReturnsAsync(Result<bool>.Success(false));
        repository.Setup(x => x.CreateAsync(It.IsAny<User>(), It.Is<Guid>(id => id != Guid.Empty), expectedHash,
                It.IsAny<DateTime>(), ct))
            .Callback<User, Guid, string, DateTime, CancellationToken>((user, session, _, expires, _) =>
            {
                persisted = user;
                persistedSession = session;
                persistedExpiry = expires;
            })
            .ReturnsAsync(Result<User>.Success(created));
        tokens.Setup(x => x.GenerateRefreshToken()).Returns(refresh);
        tokens.Setup(x => x.IssueAccessToken(created.Id, created.Email, null,
                It.Is<Guid?>(id => id.HasValue && id.Value == persistedSession && id.Value != Guid.Empty)))
            .Returns(new IssuedAccessToken(access, accessExpiry));

        var response = (await new RegisterCommandHandler(repository.Object, tokens.Object, clock)
            .Handle(new RegisterCommand(request), ct)).ShouldSucceed();

        Assert.NotNull(persisted);
        persisted.Email.Should().Be(request.Email);
        persisted.FirstName.Should().Be(request.FirstName);
        persisted.LastName.Should().Be(request.LastName);
        persisted.IsActive.Should().BeTrue();
        persisted.EmailConfirmed.Should().BeFalse();
        persisted.CreatedBy.Should().Be(request.Email);
        persisted.PasswordHash.Should().NotBe(request.Password);
        PasswordHasher.Verify(request.Password, persisted.PasswordHash).Should().BeTrue();
        persistedSession.Should().NotBe(Guid.Empty);
        persistedExpiry.Should().Be(refreshExpiry);
        response.AccessToken.Should().Be(access);
        response.RefreshToken.Should().Be(refresh);
        response.ExpiresAt.Should().Be(accessExpiry);
        response.User.Id.Should().Be(created.Id);
        response.User.Email.Should().Be(created.Email);
        response.User.FirstName.Should().Be(created.FirstName);
        response.User.LastName.Should().Be(created.LastName);
        response.User.EmailConfirmed.Should().BeTrue();
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        tokens.VerifyAll();
        tokens.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Logout_RevokesOnlySignedSession_Idempotently(bool revoked)
    {
        var ct = TestContext.Current.CancellationToken;
        var session = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(x => x.RevokeRefreshTokenAsync(42, session, ct))
            .ReturnsAsync(Result<bool>.Success(revoked));

        (await new LogoutCommandHandler(repository.Object).Handle(new LogoutCommand(42, session), ct)).ShouldSucceed();
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Logout_PersistenceFailureMapsToExpectedResult()
    {
        var ct = TestContext.Current.CancellationToken;
        var session = Guid.NewGuid();
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        repository.Setup(x => x.RevokeRefreshTokenAsync(42, session, ct))
            .ReturnsAsync(Result<bool>.Failure(Error.Failure("FIXTURE_FAILURE", "Fixture persistence failure")));

        var error = (await new LogoutCommandHandler(repository.Object).Handle(new LogoutCommand(42, session), ct))
            .ShouldFail().Error;
        error.Code.Should().Be("AUTH_LOGOUT_FAILED");
        error.Type.Should().Be(ErrorType.Failure);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
