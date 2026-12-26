using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using ResulTus;

namespace Modules.DataTable.Infrastructure.Persistence;

/// <summary>Local filesystem storage for CSV and XLSX export files.</summary>
/// <param name="options">The export options.</param>
/// <param name="logger">The logger.</param>
public sealed class ExportFileStorage(
    IOptions<DataTableExportOptions> options,
    ILogger<ExportFileStorage> logger) : IExportFileStorage
{
    /// <inheritdoc />
    public string? FindPublished(string fileName)
    {
        var path = Path.Combine(Path.GetFullPath(ResolveOutputDirectory()), SanitizeFileName(fileName, "export.csv"));
        if (!File.Exists(path))
            return null;

        // A previous attempt may have completed atomic publication before its state write
        // was acknowledged. Recover its file without querying mutable source data again.
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        return path;
    }

    /// <inheritdoc />
    public Task<Result<IExportFileWriter>> OpenWriteAsync(
        string fileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var root = Path.GetFullPath(ResolveOutputDirectory());
            Directory.CreateDirectory(root);
            var safeName = SanitizeFileName(fileName, "export.csv");
            var fullPath = Path.Combine(root, safeName);
            var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".part";
            var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true);
            return Task.FromResult<Result<IExportFileWriter>>(
                Result<IExportFileWriter>.Success(
                    new LocalExportFileWriter(fullPath, tempPath, stream, logger)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(exception, "Export file could not be created for file name {FileName}.", fileName);
            return Task.FromResult<Result<IExportFileWriter>>(
                Result<IExportFileWriter>.Failure(DataTableErrors.ExportFailed()));
        }
    }

    /// <inheritdoc />
    public Task<Result<DataTableExportDownload>> OpenReadAsync(
        string? filePath,
        string? fileName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        }

        try
        {
            var root = Path.GetFullPath(ResolveOutputDirectory());
            var fullPath = Path.GetFullPath(filePath);
            var relative = Path.GetRelativePath(root, fullPath);
            if (Path.IsPathRooted(relative)
                || relative.StartsWith("..", StringComparison.Ordinal)
                || fullPath.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(fullPath))
            {
                return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
            }

            var extension = Path.GetExtension(fullPath);
            var contentType = extension.ToLowerInvariant() switch
            {
                ".csv" => "text/csv",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                _ => null
            };
            if (contentType is null)
                return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));

            var safeName = SanitizeFileName(fileName, Path.GetFileName(fullPath));
            if (!string.Equals(Path.GetExtension(safeName), extension, StringComparison.OrdinalIgnoreCase))
                safeName = Path.GetFileName(fullPath);
            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);
            return Task.FromResult<Result<DataTableExportDownload>>(
                Result<DataTableExportDownload>.Success(
                    new DataTableExportDownload(stream, safeName, contentType)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(exception, "Export file could not be opened for request path {FilePath}.", filePath);
            return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        }
    }

    /// <summary>Removes aged export files and abandoned temporary writes.</summary>
    public void CleanupExpiredFiles(DateTime utcNow)
    {
        var root = Path.GetFullPath(ResolveOutputDirectory());
        if (!Directory.Exists(root))
            return;

        foreach (var path in Directory.EnumerateFiles(root))
        {
            var name = Path.GetFileName(path);
            var partial = name.EndsWith(".part", StringComparison.OrdinalIgnoreCase);
            var exportName = partial && name.Length > 38 ? name[..^38] : name;
            if (Path.GetExtension(exportName).ToLowerInvariant() is not (".csv" or ".xlsx"))
                continue;
            var stem = Path.GetFileNameWithoutExtension(exportName);
            if (stem.Length < 34 || stem[^33] != '-'
                || !Guid.TryParseExact(stem.AsSpan(stem.Length - 32), "N", out _))
                continue;
            try
            {
                // Completed downloads expire after 24 hours. An extra hour covers the
                // lease/completion window; .part files cannot belong to a live 5-minute export.
                var retention = partial ? TimeSpan.FromHours(1) : TimeSpan.FromHours(25);
                if (File.GetLastWriteTimeUtc(path) < utcNow - retention)
                    File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Could not remove expired export file {Path}.", path);
            }
        }
    }

    private string ResolveOutputDirectory() =>
        string.IsNullOrWhiteSpace(options.Value.OutputDirectory)
            ? Path.Combine(Path.GetTempPath(), "arquitectura-exports")
            : options.Value.OutputDirectory;

    private static string SanitizeFileName(string? fileName, string fallback)
    {
        var candidate = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? fallback : fileName);
        var cleaned = new string(candidate.Where(character => !char.IsControl(character)).ToArray()).Trim();
        return cleaned.Length == 0 ? "export.csv" : cleaned;
    }

    private sealed class LocalExportFileWriter(
        string filePath,
        string tempPath,
        FileStream stream,
        ILogger<ExportFileStorage> logger) : IExportFileWriter
    {
        private bool _completed;
        private bool _disposed;

        public Stream Content => stream;

        public async Task<Result<string>> CompleteAsync(CancellationToken cancellationToken = default)
        {
            if (_completed)
            {
                return Result<string>.Success(filePath);
            }

            try
            {
                await stream.FlushAsync(cancellationToken);
                await stream.DisposeAsync();
                cancellationToken.ThrowIfCancellationRequested();
                // Immutable publication: a previous attempt may already have published this
                // request before losing its DB completion response. Never replace that file.
                try
                {
                    File.Move(tempPath, filePath, overwrite: false);
                }
                catch (IOException) when (File.Exists(filePath))
                {
                    File.Delete(tempPath);
                    // The recovered completion receives its own 24-hour download window.
                    File.SetLastWriteTimeUtc(filePath, DateTime.UtcNow);
                }
                _completed = true;
                return Result<string>.Success(filePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                logger.LogWarning(exception, "Export file {FilePath} could not be completed.", filePath);
                return Result<string>.Failure(DataTableErrors.ExportFailed());
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_completed)
            {
                return;
            }

            try
            {
                await stream.DisposeAsync();
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Incomplete export file {FilePath} could not be removed.", filePath);
            }
        }
    }
}
