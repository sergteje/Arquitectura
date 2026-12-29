using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.HealthChecks;
using Hangfire;
using Hangfire.Storage;
using Hangfire.Storage.Monitoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class InfrastructureHealthCheckTests
{
    [Fact]
    public async Task HangfireConfiguredButUnavailable_IsUnhealthy()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = new Mock<JobStorage>();
        var monitor = new Mock<IMonitoringApi>();
        var failure = new InvalidOperationException("Storage unavailable");
        monitor.Setup(api => api.Servers()).Throws(failure);
        storage.Setup(value => value.GetMonitoringApi()).Returns(monitor.Object);
        using var services = new ServiceCollection().AddSingleton(storage.Object).BuildServiceProvider();
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = "configured" }), services);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), token);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Same(failure, result.Exception);
        Assert.Equal("Hangfire storage is not responding", result.Description);
        monitor.Verify(api => api.Servers(), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("configured")]
    public async Task HangfireWithoutStorage_IsNotReady(string connectionString)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = connectionString }), services);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("disabled", result.Description);
    }

    [Fact]
    public async Task ConfiguredHangfireWithMonitoringStorage_IsHealthy()
    {
        var monitor = new Mock<IMonitoringApi>(MockBehavior.Strict);
        monitor.Setup(api => api.Servers()).Returns(new List<ServerDto>());
        var storage = new Mock<JobStorage>();
        storage.Setup(value => value.GetMonitoringApi()).Returns(monitor.Object);
        using var services = new ServiceCollection().AddSingleton(storage.Object).BuildServiceProvider();
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = "configured" }), services);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Null(result.Exception);
        Assert.Equal("Hangfire storage is responding", result.Description);
        monitor.Verify(api => api.Servers(), Times.Once);
    }

    [Fact]
    public async Task ConfiguredHangfirePreCancellationDoesNotResolveStorage()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.Cancel();
        var services = new Mock<IServiceProvider>(MockBehavior.Strict);
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = "configured" }), services.Object);

        var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => check.CheckHealthAsync(new HealthCheckContext(), cts.Token));

        Assert.Equal(cts.Token, cancellation.CancellationToken);
        services.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RedisPingSuccess_IsHealthy()
    {
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(value => value.PingAsync(CommandFlags.None)).ReturnsAsync(TimeSpan.FromMilliseconds(1));
        var redis = Multiplexer(db);
        var result = await new RedisHealthCheck(redis.Object).CheckHealthAsync(
            new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Null(result.Exception);
        Assert.Equal("Redis is responding", result.Description);
        db.Verify(value => value.PingAsync(CommandFlags.None), Times.Once);
    }

    [Fact]
    public async Task RedisPingFailure_IsUnhealthyWithOriginalException()
    {
        var failure = new InvalidOperationException("Fixture Ping fault");
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(value => value.PingAsync(CommandFlags.None)).ThrowsAsync(failure);
        var redis = Multiplexer(db);
        var result = await new RedisHealthCheck(redis.Object).CheckHealthAsync(
            new HealthCheckContext(), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Same(failure, result.Exception);
        Assert.Equal("Redis is not responding", result.Description);
        db.Verify(value => value.PingAsync(CommandFlags.None), Times.Once);
    }

    [Fact]
    public async Task RedisPreCancellationDoesNotResolveDatabase()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.Cancel();
        var redis = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);

        var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new RedisHealthCheck(redis.Object).CheckHealthAsync(new HealthCheckContext(), cts.Token));

        Assert.Equal(cts.Token, cancellation.CancellationToken);
        redis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RedisInflightCancellationPropagatesWithoutAwaitingProviderCompletion()
    {
        var token = TestContext.Current.CancellationToken;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var db = new Mock<IDatabase>(MockBehavior.Strict);
        db.Setup(value => value.PingAsync(CommandFlags.None)).Returns(pending.Task);
        var redis = Multiplexer(db);
        try
        {
            var operation = new RedisHealthCheck(redis.Object).CheckHealthAsync(new HealthCheckContext(), cts.Token);
            Assert.False(operation.IsCompleted);
            cts.Cancel();
            var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => operation.WaitAsync(TimeSpan.FromSeconds(5), token));
            Assert.Equal(cts.Token, cancellation.CancellationToken);
            Assert.False(pending.Task.IsCompleted);
            db.Verify(value => value.PingAsync(CommandFlags.None), Times.Once);
        }
        finally
        {
            pending.TrySetResult(TimeSpan.Zero);
        }
    }

    private static Mock<IConnectionMultiplexer> Multiplexer(Mock<IDatabase> db)
    {
        var redis = new Mock<IConnectionMultiplexer>(MockBehavior.Strict);
        redis.Setup(value => value.GetDatabase(It.IsAny<int>(), It.IsAny<object>())).Returns(db.Object);
        return redis;
    }
}
