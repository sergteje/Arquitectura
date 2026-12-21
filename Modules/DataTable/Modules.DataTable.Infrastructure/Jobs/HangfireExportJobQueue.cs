using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Jobs;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Hangfire-backed export job queue.</summary>
/// <param name="serviceProvider">The service provider used to resolve the Hangfire client lazily.</param>
/// <param name="logger">The logger.</param>
public sealed class HangfireExportJobQueue(
    IServiceProvider serviceProvider,
    ILogger<HangfireExportJobQueue> logger) : IExportJobQueue
{
    /// <inheritdoc />
    public void Enqueue(Guid requestId, int userId)
    {
        var client = serviceProvider.GetService<IBackgroundJobClient>();
        if (client is null)
        {
            logger.LogWarning(
                "Hangfire is not configured; export request {RequestId} remains pending.",
                requestId);
            throw new InvalidOperationException("Background job processing is not configured.");
        }

        client.Enqueue<DataTableExportJob>(job => job.ExecuteAsync(requestId, userId));
    }
}
