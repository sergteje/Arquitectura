using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Modules.Auth.Contracts;
using Modules.Auth.Domain;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class LoginCommandHandlerTests
{
    private static FakeTimeProvider Clock() => new(new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero));

    private static string Hash(string password) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password)));

    private static User ActiveUser(string password) => new()
    {
        Id = 1,
        Email = "user@example.com",
        PasswordHash = Hash(password),
        FirstName = "Ada",
        LastName = "Lovelace",
        IsActive = true
    };

    [Fact]
    public async Task Handle_WithValidCredentials_ReturnsSession()
    {
        var user = ActiveUser("Password1!");
        var clock = Clock();
        var refreshExpiry = clock.GetUtcNow().UtcDateTime.AddDays(7);
        var accessExpiry = clock.GetUtcNow().UtcDateTime.AddMinutes(15);

        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<User>.Success(user));
        var expectedHash = user.PasswordHash;
        repository.Setup(x => x.StartSessionAsync(user, expectedHash, It.Is<Guid>(id => id != Guid.Empty),
                "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("refresh-token"))),
                refreshExpiry, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));

        var tokens = new Mock<IJwtTokenService>();
        tokens.Setup(x => x.IssueAccessToken(user.Id, user.Email, null, It.Is<Guid?>(id => id.HasValue && id.Value != Guid.Empty)))
            .Returns(new IssuedAccessToken("access-token", accessExpiry));
        tokens.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");

        var handler = new LoginCommandHandler(repository.Object, tokens.Object, clock);

        var result = await handler.Handle(
            new LoginCommand(new LoginRequest(user.Email, "Password1!")),
            CancellationToken.None);

        var response = result.ShouldSucceed();
        response.AccessToken.Should().Be("access-token");
        response.RefreshToken.Should().Be("refresh-token");
        response.ExpiresAt.Should().Be(accessExpiry);
        response.User.Email.Should().Be(user.Email);
        user.PasswordHash.Should().StartWith("PBKDF2$", "the legacy hash is upgraded on successful login");
        repository.Verify(x => x.StartSessionAsync(It.IsAny<User>(), expectedHash, It.IsAny<Guid>(),
            It.IsAny<string>(), refreshExpiry, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Refresh_RotatesOpaqueCredentialWithoutValidatingItAsJwt()
    {
        var user = ActiveUser("Password1!");
        var clock = Clock();
        var refreshExpiry = clock.GetUtcNow().UtcDateTime.AddDays(7);
        var accessExpiry = clock.GetUtcNow().UtcDateTime.AddMinutes(15);
        var repository = new Mock<IUserRepository>();
        var tokens = new Mock<IJwtTokenService>();
        tokens.Setup(x => x.GenerateRefreshToken()).Returns("next-token");
        var sessionId = Guid.NewGuid();
        tokens.Setup(x => x.IssueAccessToken(user.Id, user.Email, null, sessionId)).Returns(new IssuedAccessToken("new-access", accessExpiry));
        repository.Setup(x => x.RotateRefreshTokenAsync(
            "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("old-token"))),
            "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("next-token"))),
            refreshExpiry, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SessionIdentity>.Success(new SessionIdentity(sessionId, user.Id, user.Email)));
        var result = await new RefreshTokenCommandHandler(repository.Object, tokens.Object, clock)
            .Handle(new RefreshTokenCommand(new RefreshTokenRequest("old-token")), CancellationToken.None);
        var response = result.ShouldSucceed();
        response.RefreshToken.Should().Be("next-token");
        response.AccessToken.Should().Be("new-access");
        response.ExpiresAt.Should().Be(accessExpiry);
        tokens.Verify(x => x.ValidateToken(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithWrongPassword_ReturnsUnauthorized()
    {
        var user = ActiveUser("Password1!");

        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.GetByEmailAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<User>.Success(user));

        var handler = new LoginCommandHandler(repository.Object, Mock.Of<IJwtTokenService>(), Clock());

        var result = await handler.Handle(
            new LoginCommand(new LoginRequest(user.Email, "wrong-password")),
            CancellationToken.None);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("AUTH_INVALID_CREDENTIALS");
        error.Error.Type.Should().Be(ErrorType.Unauthorized);
    }

    [Fact]
    public async Task Handle_WhenUserDoesNotExist_ReturnsUnauthorized()
    {
        var repository = new Mock<IUserRepository>();
        repository.Setup(x => x.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<User>.Failure(Error.NotFound("USER_NOT_FOUND", "missing")));

        var handler = new LoginCommandHandler(repository.Object, Mock.Of<IJwtTokenService>(), Clock());

        var result = await handler.Handle(
            new LoginCommand(new LoginRequest("ghost@example.com", "Password1!")),
            CancellationToken.None);

        var error = result.ShouldFail();
        error.Error.Type.Should().Be(ErrorType.Unauthorized);
    }
}
