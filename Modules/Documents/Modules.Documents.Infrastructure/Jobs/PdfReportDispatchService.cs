using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modules.Documents.Errors;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Infrastructure.Jobs;

/// <summary>Durable report dispatch: SQL reserves a bounded batch, Hangfire receives only the opaque job ID.</summary>
public sealed class PdfReportDispatchService(IServiceScopeFactory scopes, ILogger<PdfReportDispatchService> logger, TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5), timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var result = await DispatchAsync(stoppingToken);
                if (result.TryGetError(out var error))
                    logger.LogWarning("PDF report dispatch returned {ErrorCode}; durable reservation will retry.", error.Code);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal hosted-service shutdown, even if stopped independently of the Host.
        }
    }

    public async Task<Result> DispatchAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IPdfReportJobRepository>();
        var queue = scope.ServiceProvider.GetRequiredService<IBackgroundJobQueue>();
        var claimed = await repository.ClaimDispatchAsync(token);

        return claimed.Ensure(jobs => jobs is not null, () => PdfReportJobErrors.DispatchFailed())
            .Bind(jobs => Enqueue(jobs, queue, token));
    }

    private Result Enqueue(List<Guid> jobs, IBackgroundJobQueue queue, CancellationToken token)
    {
        Error? firstFailure = null;
        foreach (var id in jobs)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                queue.Enqueue<PdfReportJob>(job => job.ExecuteAsync(id, CancellationToken.None));
            }
            catch (Exception exception) when (exception is InvalidOperationException or Hangfire.BackgroundJobClientException)
            {
                // External Hangfire queue boundary: no failed submission becomes a success;
                // the row remains durable and is eligible for a later dispatch reservation.
                logger.LogWarning(exception, "PDF report job {JobId} could not be dispatched.", id);
                firstFailure ??= PdfReportJobErrors.DispatchFailed();
            }
        }
        return firstFailure is { } failure ? Result.Failure(failure) : Result.Success();
    }
}
