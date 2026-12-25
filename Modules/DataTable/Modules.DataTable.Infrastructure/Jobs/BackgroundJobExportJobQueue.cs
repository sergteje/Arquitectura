using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Jobs;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Export job queue backed by the shared background job abstraction.</summary>
/// <param name="jobs">The shared background job queue.</param>
/// <param name="logger">The logger.</param>
public sealed class BackgroundJobExportJobQueue(
    IBackgroundJobQueue jobs,
    ILogger<BackgroundJobExportJobQueue> logger) : IExportJobQueue
{
    /// <inheritdoc />
    public void Enqueue(Guid requestId, int userId)
    {
        try
        {
            jobs.Enqueue<DataTableExportJob>(job => job.ExecuteAsync(requestId, userId, CancellationToken.None));
        }
        catch (InvalidOperationException)
        {
            logger.LogWarning(
                "Background job processing is not configured; export request {RequestId} remains pending.",
                requestId);
            throw;
        }
    }
}
