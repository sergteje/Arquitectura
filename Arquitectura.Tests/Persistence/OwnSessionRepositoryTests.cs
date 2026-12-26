using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Modules.Auth.Contracts;
using Modules.Auth.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class OwnSessionRepositoryTests
{
    [Fact]
    public async Task SessionQueriesAndMutations_ClassifyLocalConnectionFailure()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new UnconfiguredConnectionFactory(), logger);
        var sid = Guid.NewGuid();
        (await repository.GetOwnSessionsAsync(1, sid, ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await repository.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.All, null, ct))
            .ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().HaveCount(2);
        Assert.All(logger.Entries, x => Assert.IsType<InvalidOperationException>(x.Exception));
    }

    [Fact]
    public async Task SessionQueriesAndMutations_PropagateCancellationWithoutLogging()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new CancellingConnectionFactory(), logger);
        var sid = Guid.NewGuid();
        var list = () => repository.GetOwnSessionsAsync(1, sid, ct);
        var revoke = () => repository.RevokeOwnSessionsAsync(1, sid, SessionRevocationMode.All, null, ct);
        await list.Should().ThrowAsync<OperationCanceledException>();
        await revoke.Should().ThrowAsync<OperationCanceledException>();
        logger.Entries.Should().BeEmpty();
    }

    private sealed class UnconfiguredConnectionFactory : IDbConnectionFactory
    {
        public DbConnection CreateConnection() => new SqlConnection();
    }
}
