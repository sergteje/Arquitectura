using System.Data.Common;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;
using Moq.Protected;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class SqlHealthCheckBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProbeRunsTrivialQueryAndDisposesCommandAndConnection()
    {
        var (connection, command, factory) = Fixture();
        command.Setup(x => x.ExecuteScalarAsync(Token)).ReturnsAsync(1);
        var result = await new SqlServerHealthCheck(factory.Object).CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Null(result.Exception);
        Assert.Equal("SQL Server is responding", result.Description);
        Assert.Equal("SELECT 1", command.Object.CommandText);
        command.Verify(x => x.ExecuteScalarAsync(Token), Times.Once);
        command.Verify(x => x.DisposeAsync(), Times.Once);
        connection.Verify(x => x.OpenAsync(Token), Times.Once);
        connection.Verify(x => x.DisposeAsync(), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProbeReturnsUnhealthyForActualOpenOrQueryFailureAndCleansUp(bool failOpen)
    {
        var (connection, command, factory) = Fixture();
        var failure = new InvalidOperationException("Fixture SQL unavailable");
        if (failOpen) connection.Setup(x => x.OpenAsync(Token)).ThrowsAsync(failure);
        else command.Setup(x => x.ExecuteScalarAsync(Token)).ThrowsAsync(failure);

        var result = await new SqlServerHealthCheck(factory.Object).CheckHealthAsync(new HealthCheckContext(), Token);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Same(failure, result.Exception);
        Assert.Equal("SQL Server is not responding", result.Description);
        command.Verify(x => x.ExecuteScalarAsync(Token), failOpen ? Times.Never() : Times.Once());
        command.Verify(x => x.DisposeAsync(), failOpen ? Times.Never() : Times.Once());
        connection.Verify(x => x.DisposeAsync(), Times.Once);
    }

    private static (Mock<DbConnection>, Mock<DbCommand>, Mock<IDbConnectionFactory>) Fixture()
    {
        var connection = new Mock<DbConnection>();
        var command = new Mock<DbCommand>();
        command.SetupAllProperties();
        command.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        connection.Setup(x => x.OpenAsync(Token)).Returns(Task.CompletedTask);
        connection.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(command.Object);
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
        return (connection, command, factory);
    }
}
