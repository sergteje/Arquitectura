using Modules.DataTable.Contracts;

namespace Modules.DataTable.Persistence;

/// <summary>Opens exported files stored outside the database.</summary>
public interface IExportFileStorage
{
    /// <summary>Opens the export file for reading when it exists inside the configured export directory.</summary>
    /// <param name="filePath">The persisted file path.</param>
    /// <param name="fileName">The persisted download file name.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The downloadable file, or <c>null</c> when the path is missing, unsafe or unavailable.</returns>
    Task<DataTableExportDownload?> OpenReadAsync(
        string? filePath,
        string? fileName,
        CancellationToken cancellationToken = default);
}
