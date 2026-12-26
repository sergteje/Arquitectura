using Modules.DataTable.Contracts;
using ResulTus;

namespace Modules.DataTable.Persistence;

/// <summary>Stores and opens exported files independently of the backing storage.</summary>
public interface IExportFileStorage
{
    /// <summary>Returns the immutable file reference previously published for this request, if any.</summary>
    string? FindPublished(string fileName);

    /// <summary>Opens a new export target for writing.</summary>
    /// <param name="fileName">The requested download file name for the export.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A writer for the new export, or a failure when the target cannot be created.</returns>
    Task<Result<IExportFileWriter>> OpenWriteAsync(
        string fileName,
        CancellationToken cancellationToken = default);

    /// <summary>Discards only the deterministic scoped file after SQL proves its exact lease failed.</summary>
    Task<Result> DiscardScopedPublishedAsync(string expectedFileName,CancellationToken cancellationToken=default) =>
        Task.FromResult(Result.Failure(Modules.DataTable.Errors.DataTableErrors.ExportError()));

    /// <summary>Opens a scoped completed export by its server-derived immutable file name, not a stored path.</summary>
    Task<Result<DataTableExportDownload>> OpenScopedReadAsync(string expectedFileName,CancellationToken cancellationToken=default) =>
        Task.FromResult(Result<DataTableExportDownload>.Failure(Modules.DataTable.Errors.DataTableErrors.ExportNotFound()));

    /// <summary>Opens the export file for reading when it exists inside the configured export directory.</summary>
    /// <param name="filePath">The persisted file reference.</param>
    /// <param name="fileName">The persisted download file name.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The downloadable file, or a failure when the reference is missing, unsafe or unavailable.</returns>
    Task<Result<DataTableExportDownload>> OpenReadAsync(
        string? filePath,
        string? fileName,
        CancellationToken cancellationToken = default);
}

/// <summary>Streams one export into storage and commits its persisted reference.</summary>
public interface IExportFileWriter : IAsyncDisposable
{
    /// <summary>Gets the stream where the export writes its content.</summary>
    Stream Content { get; }

    /// <summary>Finishes the export and returns the reference to persist for later reads.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The persisted storage reference, or a failure when completion fails.</returns>
    Task<Result<string>> CompleteAsync(CancellationToken cancellationToken = default);
}
