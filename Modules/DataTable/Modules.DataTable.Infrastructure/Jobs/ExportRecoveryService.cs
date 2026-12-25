using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Recovers durable export dispatch intents and removes expired local files.</summary>
public sealed class ExportRecoveryService(
    IServiceScopeFactory scopes,
    ILogger<ExportRecoveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RecoverAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // SQL/storage/queue outages must not terminate the recovery loop.
                logger.LogError(exception, "Export recovery pass failed; retrying on the next pass.");
            }
        }
    }

    /// <summary>Reserves one bounded batch; failed enqueues become eligible again after reservation expiry.</summary>
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IDataTableRepository>();
        var queue = scope.ServiceProvider.GetRequiredService<IExportJobQueue>();
        var result = await repository.GetExportDispatchBatchAsync(cancellationToken);
        if (!result.TryGetValue(out var batch) || batch is null)
            throw new InvalidOperationException("Export dispatch reservation failed.");

        foreach (var dispatch in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                queue.Enqueue(dispatch.RequestId, dispatch.UserId);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Export dispatch {RequestId} failed; reservation will expire.", dispatch.RequestId);
            }
        }

        scope.ServiceProvider.GetRequiredService<ExportFileStorage>().CleanupExpiredFiles(DateTime.UtcNow);
    }
}
