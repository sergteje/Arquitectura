using BuildingBlocks.Infrastructure.HealthChecks;
using BuildingBlocks.Abstractions.Persistence;
using Hangfire;
using Hangfire.Storage;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Arquitectura.Tests.Integration;

public sealed class InfrastructureReadinessTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    [Fact]
    public async Task HangfireConfiguredButUnavailable_IsUnhealthy()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = new Mock<JobStorage>();
        var monitor = new Mock<IMonitoringApi>();
        monitor.Setup(api => api.Servers()).Throws(new InvalidOperationException("Storage unavailable"));
        storage.Setup(value => value.GetMonitoringApi()).Returns(monitor.Object);
        using var services = new ServiceCollection().AddSingleton(storage.Object).BuildServiceProvider();
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = "configured" }), services);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), token);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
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

    [Fact(Skip = "Requires disposable SQL.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task ConfiguredHangfireWithoutStorageSchema_IsNotReady()
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        // Same isolated database, deliberately nonexistent Hangfire schema. Never bootstrap
        // or modify it: the monitoring query itself must expose the storage failure.
        var storage = new SqlServerStorage(connectionString, new SqlServerStorageOptions
        {
            SchemaName = $"missing_{Guid.NewGuid():N}",
            PrepareSchemaIfNecessary = false,
            TryAutoDetectSchemaDependentOptions = false
        });
        using var services = new ServiceCollection().AddSingleton<JobStorage>(storage).BuildServiceProvider();
        var check = new HangfireHealthCheck(Options.Create(new DatabaseOptions { ConnectionString = connectionString }), services);
        var result = await check.CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.NotNull(result.Exception);
    }

    [Fact(Skip = "Requires disposable SQL and Redis.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task ActualHangfireStorageAndConcurrentRedisProbes_AreReady()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        var readiness = factory.Services.GetRequiredService<HealthCheckService>();
        var hangfire = await readiness.CheckHealthAsync(registration => registration.Name == "hangfire", token);
        Assert.Equal(HealthStatus.Healthy, hangfire.Status);

        var endpoint = Environment.GetEnvironmentVariable("Redis__Connection");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        using var redis = await ConnectionMultiplexer.ConnectAsync(endpoint);
        var check = new RedisHealthCheck(redis);
        var results = await Task.WhenAll(Enumerable.Range(0, 64)
            .Select(_ => check.CheckHealthAsync(new HealthCheckContext(), token)));
        Assert.All(results, result => Assert.Equal(HealthStatus.Healthy, result.Status));
    }
}
