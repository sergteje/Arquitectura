using System.Data;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Hangfire;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace BuildingBlocks.Infrastructure.HealthChecks;

/// <summary>
/// Verifies that SQL Server accepts a trivial query.
/// </summary>
/// <param name="connectionFactory">The connection factory.</param>
public sealed class SqlServerHealthCheck(IDbConnectionFactory connectionFactory) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("SQL Server is responding");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("SQL Server is not responding", exception);
        }
    }
}

/// <summary>
/// Verifies a Redis round-trip through the shared multiplexer.
/// </summary>
/// <param name="redis">The shared Redis multiplexer.</param>
public sealed class RedisHealthCheck(IConnectionMultiplexer redis) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await redis.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy("Redis is responding");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Redis is not responding", exception);
        }
    }
}

/// <summary>
/// Checks configured Hangfire storage through its monitoring API.
/// </summary>
/// <param name="databaseOptions">The database options.</param>
/// <param name="services">The service provider for the configured Hangfire storage.</param>
public sealed class HangfireHealthCheck(
    IOptions<DatabaseOptions> databaseOptions,
    IServiceProvider services) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(databaseOptions.Value.ConnectionString))
        {
            return HealthCheckResult.Unhealthy("Hangfire storage is not configured; jobs are disabled");
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var storage = services.GetService<JobStorage>();
            if (storage is null)
            {
                return HealthCheckResult.Unhealthy("Hangfire storage is configured but jobs are disabled");
            }

            // Hangfire exposes a synchronous storage monitoring API. This reads the
            // actual storage without enqueuing a job or requiring a worker to exist yet.
            await Task.Run(() => storage.GetMonitoringApi().Servers(), cancellationToken)
                .WaitAsync(cancellationToken);

            return HealthCheckResult.Healthy("Hangfire storage is responding");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Hangfire storage is not responding", exception);
        }
    }
}
