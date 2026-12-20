namespace Modules.DataTable.Jobs;

/// <summary>Queues export work for background processing.</summary>
public interface IExportJobQueue
{
    /// <summary>Enqueues the export request for background processing.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    void Enqueue(Guid requestId, int userId);
}
