using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using ResulTus;

namespace Modules.DataTable.Infrastructure.Persistence;

/// <summary>Local filesystem storage for CSV export files.</summary>
/// <param name="options">The export options.</param>
/// <param name="logger">The logger.</param>
public sealed class ExportFileStorage(
    IOptions<DataTableExportOptions> options,
    ILogger<ExportFileStorage> logger) : IExportFileStorage
{
    /// <inheritdoc />
    public Task<Result<DataTableExportDownload>> OpenReadAsync(
        string? filePath,
        string? fileName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        }

        try
        {
            var outputDirectory = string.IsNullOrWhiteSpace(options.Value.OutputDirectory)
                ? Path.Combine(Path.GetTempPath(), "arquitectura-exports")
                : options.Value.OutputDirectory;
            var root = Path.GetFullPath(outputDirectory);
            var fullPath = Path.GetFullPath(filePath);
            var relative = Path.GetRelativePath(root, fullPath);
            if (Path.IsPathRooted(relative)
                || relative.StartsWith("..", StringComparison.Ordinal)
                || !File.Exists(fullPath))
            {
                return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
            }

            var safeName = SanitizeFileName(fileName, Path.GetFileName(fullPath));
            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true);
            return Task.FromResult<Result<DataTableExportDownload>>(
                Result<DataTableExportDownload>.Success(
                    new DataTableExportDownload(stream, safeName, "text/csv")));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(exception, "Export file could not be opened for request path {FilePath}.", filePath);
            return Task.FromResult(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        }
    }

    private static string SanitizeFileName(string? fileName, string fallback)
    {
        var candidate = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? fallback : fileName);
        var cleaned = new string(candidate.Where(character => !char.IsControl(character)).ToArray()).Trim();
        return cleaned.Length == 0 ? "export.csv" : cleaned;
    }
}
