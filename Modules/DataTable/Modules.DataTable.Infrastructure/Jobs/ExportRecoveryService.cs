using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Recovers durable export dispatch intents and removes expired local files.</summary>
public sealed class ExportRecoveryService(
    IServiceScopeFactory scopes,
    ILogger<ExportRecoveryService> logger, TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var result = await RecoverAsync(stoppingToken);
                if (result.TryGetError(out var error))
                    logger.LogWarning("Export recovery pass returned {ErrorCode}; retrying on the next pass.", error.Code);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // SQL/storage/queue outages must not terminate the recovery loop.
                logger.LogError(exception, "Export recovery pass failed; retrying on the next pass.");
            }
        }
    }

    /// <summary>Reserves one bounded batch; failed enqueues become eligible again after reservation expiry.</summary>
    public async Task<Result> RecoverAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IDataTableRepository>();
        var queue = scope.ServiceProvider.GetRequiredService<IExportJobQueue>();
        var result = await repository.GetExportDispatchBatchAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // Defend against a null value from a nominally non-nullable persistence contract.
        return result.Ensure(batch => batch is not null, () => DataTableErrors.ExportError())
            .Bind(batch => RecoverBatch(batch, queue, scope.ServiceProvider, cancellationToken));
    }

    private Result RecoverBatch(List<ExportDispatch> batch, IExportJobQueue queue,
        IServiceProvider services, CancellationToken cancellationToken)
    {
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

        cancellationToken.ThrowIfCancellationRequested();
        services.GetRequiredService<ExportFileStorage>().CleanupExpiredFiles(timeProvider.GetUtcNow().UtcDateTime);
        return Result.Success();
    }
}
