using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Modules.Auth.Infrastructure.Persistence;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class PasswordChangeRepositoryTests
{
    [Fact]
    public async Task PasswordChangeCommands_ClassifyConnectionFailureWithoutExposingVerifiers()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new UnconfiguredConnectionFactory(), logger);
        var session = Guid.NewGuid();
        var expectedHash = Guid.NewGuid().ToString();
        var replacementHash = Guid.NewGuid().ToString();

        // Dapper creates the actual stored-procedure commands, then opening this
        // connection fails locally because it has no connection string.
        var lookup = await repository.GetActiveSessionPasswordHashAsync(1, session, ct);
        var change = await repository.ChangePasswordAsync(1, session, expectedHash, replacementHash, ct);

        AssertSafeFailure(lookup);
        AssertSafeFailure(change);
        logger.Entries.Should().HaveCount(2);
        foreach (var entry in logger.Entries)
        {
            entry.Level.Should().Be(LogLevel.Error);
            var exception = Assert.IsType<InvalidOperationException>(entry.Exception);
            Assert.False(exception.Message.Contains(expectedHash, StringComparison.Ordinal)
                || exception.Message.Contains(replacementHash, StringComparison.Ordinal),
                "A synthetic password verifier reached the diagnostic exception.");
        }
    }

    [Fact]
    public async Task PasswordChangeCommands_PropagateCancellationWithoutLogging()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new CancellingConnectionFactory(), logger);
        var session = Guid.NewGuid();

        var lookup = () => repository.GetActiveSessionPasswordHashAsync(1, session, ct);
        var change = () => repository.ChangePasswordAsync(1, session, Guid.NewGuid().ToString(),
            Guid.NewGuid().ToString(), ct);

        await lookup.Should().ThrowAsync<OperationCanceledException>();
        await change.Should().ThrowAsync<OperationCanceledException>();
        logger.Entries.Should().BeEmpty();
    }

    private static void AssertSafeFailure<T>(Result<T> result)
    {
        var error = result.Match(_ => throw new Xunit.Sdk.XunitException("Expected a connection failure"), captured => captured);
        error.Code.Should().Be("DATABASE_ERROR");
        error.Message.Should().NotContain("ConnectionString");
    }

    private sealed class UnconfiguredConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection() => new SqlConnection();
    }
}
