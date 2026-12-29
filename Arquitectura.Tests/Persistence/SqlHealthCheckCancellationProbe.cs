using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;
using Moq.Protected;
using Xunit;

namespace Arquitectura.Tests.Persistence;

// Disposable proof only on pre-change base: desired behavior currently expected to fail.
public sealed class SqlHealthCheckCancellationProbe
{
    [Fact]
    public async Task CallerCancellationDuringScalarQueryPropagatesAndDisposesBothResources()
    {
        var testToken = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        var pending = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var command = new Mock<DbCommand>();
        command.SetupAllProperties();
        command.Setup(x => x.ExecuteScalarAsync(cts.Token)).Returns(pending.Task);
        command.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        var connection = new Mock<DbConnection>();
        connection.Setup(x => x.OpenAsync(cts.Token)).Returns(Task.CompletedTask);
        connection.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(command.Object);
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
        var operation = new SqlServerHealthCheck(factory.Object).CheckHealthAsync(new HealthCheckContext(), cts.Token);
        Assert.False(operation.IsCompleted);
        cts.Cancel();
        pending.SetCanceled(cts.Token);
        try
        {
            var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(testToken));
            Assert.Equal(cts.Token, cancellation.CancellationToken);
        }
        finally
        {
            command.Verify(x => x.ExecuteScalarAsync(cts.Token), Times.Once);
            command.Verify(x => x.DisposeAsync(), Times.Once);
            connection.Verify(x => x.DisposeAsync(), Times.Once);
        }
    }
}
