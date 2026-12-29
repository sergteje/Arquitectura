using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Claims;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.IdentityModel.Tokens;
using ResulTus.Contracts;
using Modules.Auth.Infrastructure.Persistence;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Modules.Auth.Contracts;
using Modules.Auth.Domain;
using Modules.Auth.Features.Auth;
using Modules.Auth.Features.Auth.Handlers;
using Modules.Auth.Infrastructure.Auth;
using Modules.Auth.Infrastructure.DependencyInjection;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class AuthClockTests
{
    private static readonly DateTimeOffset Start = new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero).AddTicks(1_234_567);
    private static readonly TimeSpan CommitDuration = TimeSpan.FromSeconds(2.5);
    private const int LifetimeMinutes = 3;

    private static JwtOptions CreateOptions() => new()
    {
        Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
        Issuer = "fixture-issuer",
        Audience = "fixture-audience",
        AccessTokenMinutes = LifetimeMinutes
    };

    private static JwtTokenService Tokens(FakeTimeProvider clock) => new(Options.Create(CreateOptions()), clock);

    private static string Hash(string opaque) => "sha256:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(opaque)));

    private static User ActiveUser(string password) => new()
    {
        Id = 42, Email = "clock@example.invalid", PasswordHash = PasswordHasher.Hash(password),
        FirstName = "Clock", LastName = "Fixture", IsActive = true
    };

    private static void AssertIssued(string jwtText, DateTime expiry, FakeTimeProvider clock, int userId, Guid sessionId)
    {
        var expected = DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().AddMinutes(LifetimeMinutes).ToUnixTimeSeconds()).UtcDateTime;
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(jwtText);
        expiry.Should().Be(expected);
        expiry.Kind.Should().Be(DateTimeKind.Utc);
        (expiry.Ticks % TimeSpan.TicksPerSecond).Should().Be(0);
        jwt.ValidTo.Should().Be(expiry);
        jwt.Subject.Should().Be(userId.ToString());
        jwt.Issuer.Should().Be("fixture-issuer");
        jwt.Audiences.Should().ContainSingle().Which.Should().Be("fixture-audience");
        jwt.Header.Alg.Should().Be("HS256");
        string.IsNullOrWhiteSpace(jwt.RawSignature).Should().BeFalse();
        jwt.Claims.Single(claim => claim.Type == AuthTokenClaims.SessionId).Value.Should().Be(sessionId.ToString("D"));
    }

    [Fact]
    public async Task LoginIssuesExactJwtExpiryAfterDurableSessionWrite()
    {
        var token = TestContext.Current.CancellationToken;
        var password = Guid.NewGuid().ToString("N");
        var user = ActiveUser(password);
        var clock = new FakeTimeProvider(Start);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        Guid session = default;
        DateTime persistedExpiry = default;
        string? storedHash = null;
        repository.Setup(x => x.GetByEmailAsync(user.Email, token)).ReturnsAsync(Result<User>.Success(user));
        repository.Setup(x => x.StartSessionAsync(user, user.PasswordHash, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<DateTime>(), token))
            .Callback<User, string, Guid, string, DateTime, CancellationToken>((_, _, sid, hash, expiry, _) =>
            {
                session = sid;
                storedHash = hash;
                persistedExpiry = expiry;
                clock.Advance(CommitDuration);
            }).ReturnsAsync(Result<bool>.Success(true));

        var response = (await new LoginCommandHandler(repository.Object, Tokens(clock), clock)
            .Handle(new LoginCommand(new LoginRequest(user.Email, password)), token)).ShouldSucceed();

        session.Should().NotBeEmpty();
        persistedExpiry.Should().Be(Start.UtcDateTime.AddDays(7));
        storedHash.Should().Be(Hash(response.RefreshToken));
        AssertIssued(response.AccessToken, response.ExpiresAt, clock, user.Id, session);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RegisterIssuesExactJwtExpiryAfterDurableCreation()
    {
        var token = TestContext.Current.CancellationToken;
        var request = new RegisterRequest("register-clock@example.invalid", Guid.NewGuid().ToString("N"), "Clock", "Fixture");
        var clock = new FakeTimeProvider(Start);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        Guid session = default;
        DateTime persistedExpiry = default;
        string? storedHash = null;
        var created = new User { Id = 42, Email = request.Email, FirstName = request.FirstName, LastName = request.LastName };
        repository.Setup(x => x.ExistsAsync(request.Email, token)).ReturnsAsync(Result<bool>.Success(false));
        repository.Setup(x => x.CreateAsync(It.Is<User>(u => u.Email == request.Email), It.IsAny<Guid>(),
                It.IsAny<string>(), It.IsAny<DateTime>(), token))
            .Callback<User, Guid, string, DateTime, CancellationToken>((_, sid, hash, expiry, _) =>
            {
                session = sid;
                storedHash = hash;
                persistedExpiry = expiry;
                clock.Advance(CommitDuration);
            }).ReturnsAsync(Result<User>.Success(created));

        var response = (await new RegisterCommandHandler(repository.Object, Tokens(clock), clock)
            .Handle(new RegisterCommand(request), token)).ShouldSucceed();

        session.Should().NotBeEmpty();
        persistedExpiry.Should().Be(Start.UtcDateTime.AddDays(7));
        storedHash.Should().Be(Hash(response.RefreshToken));
        AssertIssued(response.AccessToken, response.ExpiresAt, clock, created.Id, session);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RefreshIssuesExactJwtExpiryAfterDurableRotation()
    {
        var token = TestContext.Current.CancellationToken;
        var oldRefresh = Guid.NewGuid().ToString("N");
        var identity = new SessionIdentity(Guid.NewGuid(), 42, "refresh-clock@example.invalid");
        var clock = new FakeTimeProvider(Start);
        var repository = new Mock<IUserRepository>(MockBehavior.Strict);
        DateTime persistedExpiry = default;
        string? storedHash = null;
        repository.Setup(x => x.RotateRefreshTokenAsync(Hash(oldRefresh), It.IsAny<string>(), It.IsAny<DateTime>(), token))
            .Callback<string, string, DateTime, CancellationToken>((_, hash, expiry, _) =>
            {
                storedHash = hash;
                persistedExpiry = expiry;
                clock.Advance(CommitDuration);
            }).ReturnsAsync(Result<SessionIdentity>.Success(identity));

        var response = (await new RefreshTokenCommandHandler(repository.Object, Tokens(clock), clock)
            .Handle(new RefreshTokenCommand(new RefreshTokenRequest(oldRefresh)), token)).ShouldSucceed();

        persistedExpiry.Should().Be(Start.UtcDateTime.AddDays(7));
        response.RefreshToken.Should().NotBe(oldRefresh);
        storedHash.Should().Be(Hash(response.RefreshToken));
        AssertIssued(response.AccessToken, response.ExpiresAt, clock, identity.UserId, identity.SessionId);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void AuthModuleResolvesTheOverriddenSingletonClockForItsTokenService()
    {
        var settings = CreateOptions();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = settings.Key,
            ["Jwt:Issuer"] = settings.Issuer,
            ["Jwt:Audience"] = settings.Audience,
            ["Jwt:AccessTokenMinutes"] = LifetimeMinutes.ToString()
        }).Build();

        using var defaults = new ServiceCollection().AddAuthModule(configuration).BuildServiceProvider();
        defaults.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(TimeProvider.System);

        var clock = new FakeTimeProvider(Start);
        using var provider = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddAuthModule(configuration).BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        var session = Guid.NewGuid();
        var issuer = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        var issued = issuer.IssueAccessToken(42, "clock@example.invalid", sessionId: session);
        AssertIssued(issued.Token, issued.ExpiresAtUtc, clock, 42, session);
    }

    [Fact]
    public void IssuedCredentialFormattingAndRealTokenValidationRemainSafe()
    {
        // The validator intentionally uses IdentityModel's real secure clock. No custom lifetime validator.
        var options = Options.Create(CreateOptions());
        var now = TimeProvider.System.GetUtcNow();
        var issuer = new JwtTokenService(options, new FakeTimeProvider(now));
        var expiredIssuer = new JwtTokenService(options, new FakeTimeProvider(now.AddHours(-1)));
        var issued = issuer.IssueAccessToken(42, "clock@example.invalid");
        issued.ToString().Should().NotContain(issued.Token);
        issuer.ValidateToken(issued.Token).ShouldSucceed().UserId.Should().Be(42);
        issuer.ValidateToken(expiredIssuer.IssueAccessToken(42, "clock@example.invalid").Token).ShouldFail();
    }

    [Fact]
    public void AccessTokenContainsStableIdentityAndOptionalRole()
    {
        const string email = "issuer@example.invalid";
        var options = CreateOptions();
        var service = new JwtTokenService(Options.Create(options), new FakeTimeProvider(TimeProvider.System.GetUtcNow()));
        var session = Guid.NewGuid();
        var first = new JwtSecurityTokenHandler().ReadJwtToken(service.GenerateAccessToken(42, email, "Reviewer", session));
        var second = new JwtSecurityTokenHandler().ReadJwtToken(service.GenerateAccessToken(42, email));
        first.Subject.Should().Be("42");
        first.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Email).Value.Should().Be(email);
        first.Claims.Single(c => c.Type == ClaimTypes.Role).Value.Should().Be("Reviewer");
        first.Claims.Single(c => c.Type == AuthTokenClaims.SessionId).Value.Should().Be(session.ToString("D"));
        Guid.TryParse(first.Id, out var firstId).Should().BeTrue();
        Guid.TryParse(second.Id, out var secondId).Should().BeTrue();
        firstId.Should().NotBeEmpty().And.NotBe(secondId);
        secondId.Should().NotBeEmpty();
        second.Claims.Should().NotContain(c => c.Type == ClaimTypes.Role || c.Type == AuthTokenClaims.SessionId);
        var validated = service.ValidateToken(service.GenerateAccessToken(42, email)).ShouldSucceed();
        validated.UserId.Should().Be(42);
        validated.Email.Should().Be(email);
    }

    [Fact]
    public void RefreshTokensAreIndependentOpaque64ByteCredentials()
    {
        var service = Tokens(new FakeTimeProvider(Start));
        var first = Convert.FromBase64String(service.GenerateRefreshToken());
        var second = Convert.FromBase64String(service.GenerateRefreshToken());
        first.Length.Should().Be(64);
        second.Length.Should().Be(64);
        first.Any(value => value != 0).Should().BeTrue();
        second.Any(value => value != 0).Should().BeTrue();
        first.SequenceEqual(second).Should().BeFalse();
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("key")]
    [InlineData("subject")]
    [InlineData("missing-email")]
    [InlineData("blank-email")]
    [InlineData("malformed")]
    public void InvalidAccessTokenReturnsExactUnauthorizedResult(string failure)
    {
        var options = CreateOptions();
        var now = TimeProvider.System.GetUtcNow();
        var service = new JwtTokenService(Options.Create(options), new FakeTimeProvider(now));
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, failure == "subject" ? "not-an-integer" : "42"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D"))
        };
        if (failure != "missing-email")
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, failure == "blank-email" ? " " : "issuer@example.invalid"));

        var signingKey = failure == "key" ? CreateOptions().Key : options.Key;
        var signed = new JwtSecurityToken(
            issuer: failure == "issuer" ? "untrusted-issuer" : options.Issuer,
            audience: failure == "audience" ? "untrusted-audience" : options.Audience,
            claims: claims,
            expires: now.AddMinutes(LifetimeMinutes).UtcDateTime,
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                SecurityAlgorithms.HmacSha256));
        var token = failure == "malformed" ? "not-a-token" : new JwtSecurityTokenHandler().WriteToken(signed);
        var error = service.ValidateToken(token).ShouldFail();
        error.Code.Should().Be("AUTH_INVALID_REFRESH_TOKEN");
        error.Type.Should().Be(ErrorType.Unauthorized);
    }

    [Fact]
    public void ModuleRegistersValidationAndScopedRepositoriesWithoutOpeningConnections()
    {
        var connectionFactory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = CreateOptions().Key
        }).Build();

        using var provider = new ServiceCollection().AddLogging().AddSingleton(connectionFactory.Object)
            .AddAuthModule(configuration).BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var validator = first.ServiceProvider.GetRequiredService<IContractValidator<LoginCommand>>();
        validator.Should().BeSameAs(second.ServiceProvider.GetRequiredService<IContractValidator<LoginCommand>>());
        var repository = first.ServiceProvider.GetRequiredService<IUserRepository>();
        repository.Should().BeOfType<UserRepository>();
        repository.Should().BeSameAs(first.ServiceProvider.GetRequiredService<IUserRepository>());
        repository.Should().NotBeSameAs(second.ServiceProvider.GetRequiredService<IUserRepository>());
        connectionFactory.VerifyNoOtherCalls();
    }
}
