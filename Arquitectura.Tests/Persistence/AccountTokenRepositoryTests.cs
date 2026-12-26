using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Modules.Auth.Infrastructure.Persistence;
using Modules.Auth.Services;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class AccountTokenRepositoryTests
{
    [Fact]
    public async Task AccountTokenCommands_ClassifyLocalConnectionFailure()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new UnconfiguredConnectionFactory(), logger);
        var hash = AccountToken.Hash(AccountToken.Generate());
        var issued = await repository.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, hash,
            "fixture@example.invalid", null, null, ct);
        var reset = await repository.ResetPasswordAsync(hash, Guid.NewGuid().ToString(), ct);
        var verify = await repository.VerifyEmailAsync(hash, ct);
        issued.ShouldFail().Code.Should().Be("DATABASE_ERROR");
        reset.ShouldFail().Code.Should().Be("DATABASE_ERROR");
        verify.ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(3);
        Assert.All(logger.Entries, entry => Assert.IsType<InvalidOperationException>(entry.Exception));
    }

    [Fact]
    public async Task AccountTokenCommands_PropagateCancellationWithoutLogging()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new CancellingConnectionFactory(), logger);
        var hash = AccountToken.Hash(AccountToken.Generate());
        var issue = () => repository.IssueAccountTokenAsync(AccountTokenPurpose.PasswordReset, hash,
            "fixture@example.invalid", null, null, ct);
        var reset = () => repository.ResetPasswordAsync(hash, Guid.NewGuid().ToString(), ct);
        var verify = () => repository.VerifyEmailAsync(hash, ct);
        await issue.Should().ThrowAsync<OperationCanceledException>();
        await reset.Should().ThrowAsync<OperationCanceledException>();
        await verify.Should().ThrowAsync<OperationCanceledException>();
        logger.Entries.Should().BeEmpty();
    }

    private sealed class UnconfiguredConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection() => new SqlConnection();
    }
}
