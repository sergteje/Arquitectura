using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using ResulTus;
using Modules.DataTable.Scoped;

namespace Modules.DataTable.Infrastructure.Persistence;

/// <summary>Local filesystem storage for CSV and XLSX export files.</summary>
/// <param name="options">The export options.</param>
/// <param name="logger">The logger.</param>
/// <param name="timeProvider">The UTC clock for deliberate recovery touches of already published files.</param>
public sealed class ExportFileStorage(
    IOptions<DataTableExportOptions> options,
    ILogger<ExportFileStorage> logger,
    TimeProvider timeProvider) : IExportFileStorage
{
    /// <inheritdoc />
    public string? FindPublished(string fileName)
    {
        var scoped = IsScopedFileName(fileName);
        var directory = scoped ? ResolveScopedDirectory() : Path.GetFullPath(ResolveOutputDirectory());
        if (directory is null) return null;
        var path = Path.Combine(directory, SanitizeFileName(fileName, "export.csv"));
        if (!File.Exists(path) || (scoped && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)))
            return null;

        // A previous attempt may have completed atomic publication before its state write
        // was acknowledged. Recover its file without querying mutable source data again.
        File.SetLastWriteTimeUtc(path, timeProvider.GetUtcNow().UtcDateTime);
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
            var scoped = IsScopedFileName(fileName);
            var root = scoped ? ResolveScopedDirectory() : Path.GetFullPath(ResolveOutputDirectory());
            if(root is null) return Task.FromResult(Result<IExportFileWriter>.Failure(DataTableErrors.ExportFailed()));
            Directory.CreateDirectory(root);
            var safeName = SanitizeFileName(fileName, "export.csv");
            var fullPath = Path.Combine(root, safeName);
            var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".part";
            var streamOptions = new FileStreamOptions
            {
                Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None,
                BufferSize=81920,Options=FileOptions.Asynchronous,
            };
            if(scoped && !OperatingSystem.IsWindows()) streamOptions.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
            var stream=new FileStream(tempPath,streamOptions);
            return Task.FromResult<Result<IExportFileWriter>>(
                Result<IExportFileWriter>.Success(
                    new LocalExportFileWriter(fullPath, tempPath, stream, logger, timeProvider)));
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
                || relative.Contains(Path.DirectorySeparatorChar) || relative.Contains(Path.AltDirectorySeparatorChar)
                || IsScopedFileName(relative)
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

    public Task<Result<DataTableExportDownload>> OpenScopedReadAsync(string expectedFileName,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(!IsScopedFileName(expectedFileName)) return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        try
        {
            var root=ResolveScopedDirectory();
            if(root is null) return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
            var fullPath=Path.Combine(root,expectedFileName);
            if(File.GetAttributes(fullPath).HasFlag(FileAttributes.ReparsePoint))
                return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
            var stream=new FileStream(fullPath,FileMode.Open,FileAccess.Read,FileShare.Read,81920,useAsync:true);
            var contentType=expectedFileName.EndsWith(".csv",StringComparison.Ordinal)?"text/csv":
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            return Task.FromResult(Result<DataTableExportDownload>.Success(new(stream,expectedFileName,contentType)));
        }
        catch(Exception exception) when(exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning("Scoped export file could not be opened.");
            return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        }
    }

    public Task<Result> DiscardScopedPublishedAsync(string expectedFileName,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(!IsScopedFileName(expectedFileName))return Task.FromResult(Result.Failure(DataTableErrors.ExportNotFound()));
        try
        {
            var root=ResolveScopedDirectory();
            if(root is null)return Task.FromResult(Result.Failure(DataTableErrors.ExportError()));
            var fullPath=Path.Combine(root,expectedFileName);
            if(File.GetAttributes(fullPath).HasFlag(FileAttributes.ReparsePoint))
                return Task.FromResult(Result.Failure(DataTableErrors.ExportError()));
            File.Delete(fullPath);
            return Task.FromResult(Result.Success());
        }
        catch(Exception exception) when(exception is FileNotFoundException or DirectoryNotFoundException)
        {return Task.FromResult(Result.Success());}
        catch(Exception exception) when(exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning("Scoped export file could not be discarded; bounded retention cleanup remains active.");
            return Task.FromResult(Result.Failure(DataTableErrors.ExportError()));
        }
    }

    private static bool IsScopedFileName(string fileName) =>
        fileName.StartsWith(LabRequestGridPolicy.TableKey+"-",StringComparison.Ordinal)
        && Path.GetFileName(fileName)==fileName
        && Path.GetExtension(fileName) is ".csv" or ".xlsx"
        && Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName).AsSpan(LabRequestGridPolicy.TableKey.Length+1),"N",out _);

    // Keep private exports out of the legacy global directory and restrict local OS access.
    // The configured parent is service-controlled; refuse a linked or non-private scoped directory.
    private string? ResolveScopedDirectory()
    {
        var parent=Path.GetFullPath(ResolveOutputDirectory());
        if(Directory.Exists(parent)&&File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint)) return null;
        Directory.CreateDirectory(parent);
        var root=Path.Combine(parent,"scoped");
        if(OperatingSystem.IsWindows()) Directory.CreateDirectory(root);
        else Directory.CreateDirectory(root,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        if(File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) return null;
        if(!OperatingSystem.IsWindows() && File.GetUnixFileMode(root)!=(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute)) return null;
        return root;
    }

    /// <summary>Removes aged export files and abandoned temporary writes.</summary>
    public void CleanupExpiredFiles(DateTime utcNow)
    {
        var root = Path.GetFullPath(ResolveOutputDirectory());
        if (!Directory.Exists(root))
            return;

        CleanupDirectory(root,utcNow);
        var scoped = Path.Combine(root,"scoped");
        if(Directory.Exists(scoped) && !File.GetAttributes(scoped).HasFlag(FileAttributes.ReparsePoint))
            CleanupDirectory(scoped,utcNow);
    }

    private void CleanupDirectory(string root,DateTime utcNow)
    {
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
        ILogger<ExportFileStorage> logger,
        TimeProvider timeProvider) : IExportFileWriter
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
                    File.SetLastWriteTimeUtc(filePath, timeProvider.GetUtcNow().UtcDateTime);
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
