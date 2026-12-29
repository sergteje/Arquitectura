using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Auth.Domain;
using Modules.Auth.Infrastructure.Persistence;
using Modules.Auth.Persistence;
using Modules.Auth.Services;
using Moq;
using Moq.Protected;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class AuthUserRepositoryContractTests
{
    private const int UserId = 42;
    private const string Email = "fixture@example.invalid";
    private const string OldVerifier = "fixture-old-verifier";
    private const string NewVerifier = "fixture-new-verifier";
    private static readonly Guid Session = Guid.Parse("a23ddf56-e38e-4621-b54b-cb07cfbc1301");
    private static readonly Guid OtherSession = Guid.Parse("a23ddf56-e38e-4621-b54b-cb07cfbc1302");
    private static readonly DateTime Expires = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UserLookupsPreserveExactIdentityAndTypedMissingResults()
    {
        foreach (var byEmail in new[] { true, false })
        {
            foreach (var found in new[] { true, false })
            {
                using var fixture = Fixture.Reader(found, ("Id", typeof(int), UserId),
                    ("Email", typeof(string), Email), ("PasswordHash", typeof(string), OldVerifier));
                var repository = fixture.Repository();
                var result = byEmail ? await repository.GetByEmailAsync(Email, Token) : await repository.GetByIdAsync(UserId, Token);
                if (found)
                {
                    var user = result.ShouldSucceed();
                    user.Id.Should().Be(UserId);
                    user.Email.Should().Be(Email);
                    user.PasswordHash.Should().Be(OldVerifier);
                }
                else
                    result.ShouldFail().Code.Should().Be(byEmail ? "USER_NOT_FOUND" : "USER_NOT_FOUND_BY_ID");

                if (byEmail)
                    fixture.Check("sp_User_GetByEmail", ("Email", Email));
                else
                    fixture.Check("sp_User_GetById", ("Id", UserId));
            }
        }
    }

    [Fact]
    public async Task RefreshRotationPreservesVerifiersAndReturnsOnlyPersistedSessionIdentity()
    {
        foreach (var found in new[] { true, false })
        {
            using var fixture = Fixture.Reader(found, ("SessionId", typeof(Guid), Session),
                ("UserId", typeof(int), UserId), ("Email", typeof(string), Email));
            var result = await fixture.Repository().RotateRefreshTokenAsync(OldVerifier, NewVerifier, Expires, Token);
            fixture.Check("sp_User_RotateRefreshToken", ("OldHash", OldVerifier), ("NewHash", NewVerifier), ("ExpiresAt", Expires));
            if (found)
                result.ShouldSucceed().Should().Be(new SessionIdentity(Session, UserId, Email));
            else
                result.ShouldFail().Code.Should().Be("AUTH_INVALID_REFRESH_TOKEN");
        }
    }

    [Fact]
    public async Task RevokeAndExistsInterpretPositiveScalarOnly()
    {
        foreach (var status in new[] { -1, 0, 1, 2 })
        {
            using (var fixture = Fixture.Scalar(status))
            {
                (await fixture.Repository().RevokeRefreshTokenAsync(UserId, Session, Token))
                    .ShouldSucceed().Should().Be(status > 0);
                fixture.Check("sp_User_RevokeRefreshToken", ("UserId", UserId), ("SessionId", Session));
            }
            using (var fixture = Fixture.Scalar(status))
            {
                (await fixture.Repository().ExistsAsync(Email, Token)).ShouldSucceed().Should().Be(status > 0);
                fixture.Check("sp_User_Exists", ("Email", Email));
            }
        }
    }

    [Fact]
    public async Task PasswordVerifierAndChangePreserveSignedSessionAndCompareExchangeInputs()
    {
        foreach (var found in new[] { true, false })
        {
            using var fixture = Fixture.Reader(found, ("PasswordHash", typeof(string), OldVerifier));
            var result = await fixture.Repository().GetActiveSessionPasswordHashAsync(UserId, Session, Token);
            fixture.Check("sp_User_GetActiveSessionPasswordHash", ("UserId", UserId), ("SessionId", Session));
            if (found)
                result.ShouldSucceed().Should().Be(OldVerifier);
            else
                result.ShouldFail().Code.Should().Be("AUTH_SESSION_STALE");
        }
        foreach (var status in new[] { 0, 1, 2 })
        {
            using var fixture = Fixture.Scalar(status);
            (await fixture.Repository().ChangePasswordAsync(UserId, Session, OldVerifier, NewVerifier, Token))
                .ShouldSucceed().Should().Be(status == 1);
            fixture.Check("sp_User_ChangePassword", ("UserId", UserId), ("SessionId", Session),
                ("ExpectedPasswordHash", OldVerifier), ("PasswordHash", NewVerifier));
        }
    }

    [Fact]
    public async Task OwnSessionListNormalizesUtcAndRevocationPreservesEveryOutcome()
    {
        var expiresWithoutZone = DateTime.SpecifyKind(Expires, DateTimeKind.Unspecified);
        using (var fixture = Fixture.Reader(true, ("Id", typeof(Guid), OtherSession),
            ("ExpiresAt", typeof(DateTime), expiresWithoutZone), ("IsCurrent", typeof(bool), false)))
        {
            var sessions = (await fixture.Repository().GetOwnSessionsAsync(UserId, Session, Token)).ShouldSucceed();
            var session = Assert.Single(sessions);
            session.Id.Should().Be(OtherSession);
            session.ExpiresAt.Should().Be(Expires);
            session.ExpiresAt.Kind.Should().Be(DateTimeKind.Utc);
            session.IsCurrent.Should().BeFalse();
            fixture.Check("sp_User_ListSessions", ("UserId", UserId), ("CurrentSessionId", Session));
        }
        using (var fixture = Fixture.Reader(false, ("Id", typeof(Guid), OtherSession),
            ("ExpiresAt", typeof(DateTime), expiresWithoutZone), ("IsCurrent", typeof(bool), false)))
        {
            (await fixture.Repository().GetOwnSessionsAsync(UserId, Session, Token)).ShouldSucceed().Should().BeEmpty();
            fixture.Check("sp_User_ListSessions", ("UserId", UserId), ("CurrentSessionId", Session));
        }

        foreach (var outcome in Enum.GetValues<SessionRevocationOutcome>())
        {
            using var fixture = Fixture.Scalar((int)outcome);
            (await fixture.Repository().RevokeOwnSessionsAsync(UserId, Session, SessionRevocationMode.Individual, OtherSession, Token))
                .ShouldSucceed().Should().Be(outcome);
            fixture.Check("sp_User_RevokeSessions", ("UserId", UserId), ("CurrentSessionId", Session),
                ("Mode", (byte)SessionRevocationMode.Individual), ("TargetSessionId", OtherSession));
        }
    }

    [Fact]
    public async Task AccountTokenIssuanceUsesPurposeBoundVerifierAndReturnsNullableTrustedRecipient()
    {
        foreach (var found in new[] { true, false })
        {
            using (var fixture = Fixture.Reader(found, ("Email", typeof(string), Email)))
            {
                (await fixture.Repository().IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, NewVerifier, Email, null, null, Token))
                    .ShouldSucceed().Should().Be(found ? Email : null);
                fixture.Check("sp_User_IssueAccountToken", ("Purpose", (byte)AccountTokenPurpose.PasswordReset),
                    ("TokenHash", NewVerifier), ("Email", Email), ("UserId", DBNull.Value), ("SessionId", DBNull.Value));
            }
            using (var fixture = Fixture.Reader(found, ("Email", typeof(string), Email)))
            {
                (await fixture.Repository().IssueAccountTokenAsync(AccountTokenPurpose.EmailVerification, NewVerifier, null, UserId, Session, Token))
                    .ShouldSucceed().Should().Be(found ? Email : null);
                fixture.Check("sp_User_IssueAccountToken", ("Purpose", (byte)AccountTokenPurpose.EmailVerification),
                    ("TokenHash", NewVerifier), ("Email", DBNull.Value), ("UserId", UserId), ("SessionId", Session));
            }
        }
    }

    [Fact]
    public async Task AccountTokenConsumptionRequiresExactlyOneAffectedRow()
    {
        foreach (var status in new[] { 0, 1, 2 })
        {
            using (var fixture = Fixture.Scalar(status))
            {
                (await fixture.Repository().ResetPasswordAsync(OldVerifier, NewVerifier, Token)).ShouldSucceed().Should().Be(status == 1);
                fixture.Check("sp_User_ResetPassword", ("TokenHash", OldVerifier), ("PasswordHash", NewVerifier));
            }
            using (var fixture = Fixture.Scalar(status))
            {
                (await fixture.Repository().VerifyEmailAsync(OldVerifier, Token)).ShouldSucceed().Should().Be(status == 1);
                fixture.Check("sp_User_VerifyEmail", ("TokenHash", OldVerifier));
            }
        }
    }

    [Fact]
    public async Task CreateAndStartSessionPreserveUserVerifierAndAtomicSessionParameters()
    {
        var user = new User { Email = Email, PasswordHash = NewVerifier, FirstName = "Fixture", LastName = "Account", CreatedBy = "fixture" };
        using (var fixture = Fixture.Scalar(UserId))
        {
            var persisted = (await fixture.Repository().CreateAsync(user, Session, OldVerifier, Expires, Token)).ShouldSucceed();
            persisted.Should().BeSameAs(user);
            persisted.Id.Should().Be(UserId);
            fixture.Check("sp_User_Create", ("Email", Email), ("PasswordHash", NewVerifier), ("FirstName", "Fixture"),
                ("LastName", "Account"), ("PhoneNumber", DBNull.Value), ("CreatedBy", "fixture"), ("SessionId", Session),
                ("RefreshTokenHash", OldVerifier), ("ExpiresAt", Expires));
        }
        foreach (var status in new[] { 0, 1, 2 })
        {
            using var fixture = Fixture.Scalar(status);
            (await fixture.Repository().StartSessionAsync(user, OldVerifier, Session, NewVerifier, Expires, Token))
                .ShouldSucceed().Should().Be(status == 1);
            fixture.Check("sp_User_StartSession", ("UserId", UserId), ("ExpectedPasswordHash", OldVerifier),
                ("PasswordHash", NewVerifier), ("SessionId", Session), ("RefreshTokenHash", NewVerifier), ("ExpiresAt", Expires));
        }
    }

    // Only the parameter collection is a real SqlCommand. The repository receives exclusively mocked
    // ADO objects and in-memory results; there is no connection string or actual SQL connection.
    private sealed class Fixture : IDisposable
    {
        private readonly DataTable _table;
        private readonly SqlCommand _parameters = new();
        private readonly Mock<DbCommand> _command = new();
        private readonly Mock<IDbConnectionFactory> _factory = new(MockBehavior.Strict);

        private Fixture(DataTable table, object? scalar)
        {
            _table = table;
            _command.SetupAllProperties();
            _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
            _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(() => new SqlParameter());
            _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",
                ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>()).ReturnsAsync(() => _table.CreateDataReader());
            _command.Setup(x => x.ExecuteScalarAsync(It.IsAny<CancellationToken>())).ReturnsAsync(scalar);
            var connection = new Mock<DbConnection>();
            connection.SetupGet(x => x.State).Returns(ConnectionState.Open);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
            _factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
        }

        public static Fixture Reader(bool hasRow, params (string Name, Type Type, object Value)[] columns)
        {
            var table = new DataTable();
            foreach (var column in columns)
                table.Columns.Add(column.Name, column.Type);
            if (hasRow)
                table.Rows.Add(columns.Select(x => x.Value).ToArray());
            return new Fixture(table, null);
        }

        public static Fixture Scalar(int value) => new(new DataTable(), value);

        public UserRepository Repository() => new(_factory.Object, new RecordingLogger<UserRepository>());

        public void Check(string procedure, params (string Name, object Value)[] parameters)
        {
            _command.Object.CommandText.Should().Be(procedure);
            _command.Object.CommandType.Should().Be(CommandType.StoredProcedure);
            _parameters.Parameters.Count.Should().Be(parameters.Length);
            foreach (var parameter in parameters)
                _parameters.Parameters[parameter.Name].Value.Should().Be(parameter.Value);
            _factory.Verify(x => x.CreateConnection(), Times.Once);
        }

        public void Dispose()
        {
            _parameters.Dispose();
            _table.Dispose();
        }
    }
}
