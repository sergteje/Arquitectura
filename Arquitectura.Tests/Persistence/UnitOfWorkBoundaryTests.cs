using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Moq;
using Moq.Protected;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class UnitOfWorkBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, ConnectionState.Closed)]
    [InlineData(false, ConnectionState.Open)]
    public async Task CompletionDisposesTransactionOnceAndClearsIt(bool commit, ConnectionState initialState)
    {
        var (connection, transaction, factory) = Fixture(initialState, Token);
        var unit = new UnitOfWork(factory.Object);
        Assert.Same(connection.Object, unit.Connection);
        await unit.CommitAsync(Token);
        await unit.RollbackAsync(Token);
        await unit.BeginTransactionAsync(Token);
        Assert.Same(transaction.Object, unit.Transaction);
        if (commit) await unit.CommitAsync(Token);
        else await unit.RollbackAsync(Token);
        Assert.Null(unit.Transaction);
        await unit.CommitAsync(Token);
        await unit.RollbackAsync(Token);
        await unit.DisposeAsync();
        await unit.DisposeAsync();
        unit.Dispose();

        connection.Verify(x => x.OpenAsync(Token), initialState == ConnectionState.Closed ? Times.Once() : Times.Never());
        transaction.Verify(x => x.CommitAsync(Token), commit ? Times.Once() : Times.Never());
        transaction.Verify(x => x.RollbackAsync(Token), commit ? Times.Never() : Times.Once());
        transaction.Verify(x => x.DisposeAsync(), Times.Once);
        connection.Verify(x => x.DisposeAsync(), Times.Once);
        factory.Verify(x => x.CreateConnection(), Times.Once);
    }

    [Fact]
    public async Task FailedCommitKeepsTransactionForExplicitRollbackAndCleanup()
    {
        var (connection, transaction, factory) = Fixture(ConnectionState.Open, Token);
        var error = new InvalidOperationException("Fixture commit fault");
        transaction.Setup(x => x.CommitAsync(Token)).ThrowsAsync(error);
        var unit = new UnitOfWork(factory.Object);
        await unit.BeginTransactionAsync(Token);
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitAsync(Token));
        Assert.Same(error, thrown);
        Assert.Same(transaction.Object, unit.Transaction);
        transaction.Verify(x => x.DisposeAsync(), Times.Never);

        await unit.RollbackAsync(Token);
        Assert.Null(unit.Transaction);
        await unit.DisposeAsync();
        transaction.Verify(x => x.RollbackAsync(Token), Times.Once);
        transaction.Verify(x => x.DisposeAsync(), Times.Once);
        connection.Verify(x => x.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task PreCancelledRollbackTokenIsForwardedAndDisposalStillReleasesBothResources()
    {
        var (connection, transaction, factory) = Fixture(ConnectionState.Open, Token);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cts.Cancel();
        transaction.Setup(x => x.RollbackAsync(cts.Token)).Returns(Task.FromCanceled(cts.Token));
        var unit = new UnitOfWork(factory.Object);
        await unit.BeginTransactionAsync(Token);
        var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => unit.RollbackAsync(cts.Token));
        Assert.Equal(cts.Token, cancellation.CancellationToken);
        Assert.Same(transaction.Object, unit.Transaction);

        await unit.DisposeAsync();
        await unit.DisposeAsync();
        unit.Dispose();
        transaction.Verify(x => x.DisposeAsync(), Times.Once);
        connection.Verify(x => x.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task SynchronousDisposeReleasesAnActiveTransactionOnce()
    {
        var (connection, transaction, factory) = Fixture(ConnectionState.Open, Token);
        var workFactory = new UnitOfWorkFactory(factory.Object);
        var unit = workFactory.Create();
        await unit.BeginTransactionAsync(Token);
        unit.Dispose();
        unit.Dispose();
        await unit.DisposeAsync();
        transaction.Protected().Verify("Dispose", Times.Once(), ItExpr.Is<bool>(value => value));
        connection.Protected().Verify("Dispose", Times.Once(), ItExpr.Is<bool>(value => value));
        transaction.Verify(x => x.DisposeAsync(), Times.Never);
        connection.Verify(x => x.DisposeAsync(), Times.Never);
    }

    [Fact]
    public void NullFactoryIsRejectedBeforeOpeningAnyConnection()
    {
        var error = Assert.Throws<ArgumentNullException>(() => new UnitOfWork(null!));
        Assert.Equal("connectionFactory", error.ParamName);
    }

    [Fact]
    public async Task QueryMaterializesRowsAndForwardsParametersAndActiveTransaction()
    {
        using var fixture = new LabRequestSqlFixture([("Value", typeof(int), 42)]);
        var connection = Mock.Get(fixture.Connection);
        var transaction = new Mock<DbTransaction>();
        connection.Protected().Setup<ValueTask<DbTransaction>>("BeginDbTransactionAsync",
                ItExpr.IsAny<IsolationLevel>(), ItExpr.Is<CancellationToken>(value => value == Token))
            .Returns(new ValueTask<DbTransaction>(transaction.Object));
        await using var unit = new UnitOfWork(fixture.ConnectionFactory);
        await unit.BeginTransactionAsync(Token);

        var rows = await unit.QueryAsync<int>("SELECT @Value", new { Value = 42 }, Token);
        Assert.Equal(42, Assert.Single(rows));
        Assert.Equal(42, fixture.Value("Value"));
        Assert.Same(transaction.Object, fixture.AssignedTransaction);
        Assert.Same(transaction.Object, unit.Transaction);
    }

    private static (Mock<DbConnection>, Mock<DbTransaction>, Mock<IDbConnectionFactory>) Fixture(ConnectionState state, CancellationToken token)
    {
        var connection = new Mock<DbConnection>();
        var transaction = new Mock<DbTransaction>();
        connection.SetupGet(x => x.State).Returns(state);
        connection.Setup(x => x.OpenAsync(token)).Returns(Task.CompletedTask);
        connection.Protected().Setup<ValueTask<DbTransaction>>("BeginDbTransactionAsync",
            ItExpr.IsAny<IsolationLevel>(), ItExpr.Is<CancellationToken>(value => value == token))
            .Returns(new ValueTask<DbTransaction>(transaction.Object));
        transaction.Setup(x => x.CommitAsync(token)).Returns(Task.CompletedTask);
        transaction.Setup(x => x.RollbackAsync(token)).Returns(Task.CompletedTask);
        transaction.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        connection.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
        return (connection, transaction, factory);
    }
}
