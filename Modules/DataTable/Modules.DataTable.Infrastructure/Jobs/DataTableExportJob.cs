using System.Globalization;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Background job that writes a CSV export from a grid provider.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
/// <param name="fileStorage">The storage for streaming and reading export files.</param>
/// <param name="logger">The logger.</param>
public sealed class DataTableExportJob(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry,
    IExportFileStorage fileStorage,
    ILogger<DataTableExportJob> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxRows = 100_000;
    private const int MaxFileBytes = 128 * 1024 * 1024;

    /// <summary>Compatibility entry point for jobs persisted before cancellation support was introduced.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    [BackgroundJobRetry(Attempts = 0)]
    [DisableConcurrentJobExecution(300)]
    public Task ExecuteAsync(Guid requestId, int userId) => ExecuteAsync(requestId, userId, CancellationToken.None);

    /// <summary>Executes the export request and writes the CSV file.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    /// <param name="cancellationToken">The worker cancellation token.</param>
    [BackgroundJobRetry(Attempts = 0)]
    [DisableConcurrentJobExecution(300)]
    public async Task ExecuteAsync(Guid requestId, int userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var recordResult = await repository.GetExportRequestAsync(userId, requestId, cancellationToken);
        if (!recordResult.TryGetValue(out var record) || record is null)
        {
            if (recordResult.TryGetError(out var lookupError) && lookupError.Code == "EXPORT_NOT_FOUND")
            {
                logger.LogWarning("Export request {RequestId} was not found for user {UserId}.", requestId, userId);
                return;
            }

            throw new InvalidOperationException("Export request lookup failed.");
        }

        if (record.Status == "Failed")
            throw new InvalidOperationException("Export request is already in failed terminal state.");

        if (record.Status == "Completed")
        {
            logger.LogInformation(
                "Export request {RequestId} is already in terminal state {Status}.",
                requestId,
                record.Status);
            return;
        }

        var executionId = Guid.NewGuid();
        var claim = await repository.ClaimExportRequestAsync(userId, requestId, executionId, cancellationToken);
        if (!claim.TryGetValue(out var claimed))
            throw new InvalidOperationException("Export execution lease could not be acquired.");
        if (!claimed)
            return; // A duplicate, terminal, exhausted or still-leased export must not execute.

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        Result<ExportFile> outcome;
        try
        {
            outcome = await RunAsync(record, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown is retryable. If releasing the lease fails, the dispatcher recovers it
            // after its expiry. Use an independent bounded token for the state write.
            await PersistStateAsync(requestId, executionId, "Pending", null, null, null);
            throw;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            outcome = Result<ExportFile>.Failure(DataTableErrors.ExportTimeout());
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Export request {RequestId} failed unexpectedly.", requestId);
            outcome = Result<ExportFile>.Failure(DataTableErrors.ExportFailed());
        }

        if (outcome.TryGetValue(out var export) && export is not null)
        {
            // An ambiguous state write must not be overwritten as Failed. The dispatcher
            // can recover the same request; storage only publishes one immutable complete file.
            await PersistStateAsync(requestId, executionId, "Completed", export.FilePath, export.FileName, null);
            return;
        }

        outcome.TryGetError(out var error);
        await PersistStateAsync(requestId, executionId, "Failed", null, null,
            error.Message ?? DataTableErrors.ExportRequestInvalid().Message);
        throw new InvalidOperationException("Export execution failed.");
    }

    private async Task PersistStateAsync(
        Guid requestId, Guid executionId, string status, string? filePath, string? fileName, string? errorMessage)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result = await repository.CompleteExportRequestAsync(
            requestId, executionId, status, filePath, fileName, errorMessage, timeout.Token);
        if (!result.IsSuccess)
        {
            logger.LogError("Export request {RequestId} could not be marked as {Status}.", requestId, status);
            throw new InvalidOperationException("Export state persistence failed.");
        }
    }

    private async Task<Result<ExportFile>> RunAsync(ExportRequestRecord record, CancellationToken cancellationToken)
    {
        var definitionResult = await repository.GetDefinitionAsync(record.TableKey, cancellationToken);
        if (!definitionResult.TryGetValue(out var definition) || definition is null || definition.Columns.Count == 0)
        {
            return Result<ExportFile>.Failure(DataTableErrors.ExportDefinitionNotFound());
        }

        if (!definition.Capabilities.Export)
        {
            return Result<ExportFile>.Failure(DataTableErrors.ExportNotSupported());
        }

        var provider = providerRegistry.Resolve(record.TableKey);
        if (provider is null)
        {
            return Result<ExportFile>.Failure(DataTableErrors.ExportDefinitionNotFound());
        }

        List<DataTableFilterDto> filters;
        DataTableFilterGroupDto? filterGroup;
        List<DataTableSortDto> sorting;
        try
        {
            (filters, filterGroup) = ExportFilterPayload.Read(record.FiltersJson);
            sorting = string.IsNullOrWhiteSpace(record.SortingJson)
                ? []
                : JsonSerializer.Deserialize<List<DataTableSortDto>>(record.SortingJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return Result<ExportFile>.Failure(DataTableErrors.ExportRequestInvalid());
        }

        var baseQuery = new DataTableQueryRequestDto
        {
            Page = record.Page ?? 1,
            PageSize = record.PageSize ?? definition.DefaultPageSize,
            Search = record.Search,
            Sorting = sorting,
            Filters = filters,
            FilterGroup = filterGroup
        };

        if (DataTableQueryRules.Validate(baseQuery, definition) is Error validationError)
        {
            return Result<ExportFile>.Failure(validationError);
        }

        var columns = definition.Columns.OrderBy(column => column.Order).ToList();
        var safeKey = new string(record.TableKey.Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrEmpty(safeKey))
        {
            safeKey = "export";
        }

        var fileName = $"{safeKey}-{record.RequestId:N}.csv";
        cancellationToken.ThrowIfCancellationRequested();
        if (fileStorage.FindPublished(fileName) is { } publishedPath)
            return Result<ExportFile>.Success(new ExportFile(publishedPath, fileName));

        var openResult = await fileStorage.OpenWriteAsync(fileName, cancellationToken);
        if (!openResult.TryGetValue(out var fileWriter) || fileWriter is null)
        {
            openResult.TryGetError(out var openError);
            return Result<ExportFile>.Failure(openError);
        }

        await using (fileWriter)
        {
            await using (var csvWriter = new StreamWriter(
                fileWriter.Content,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                bufferSize: 1024,
                leaveOpen: true))
            {
                long bytesWritten = 0;
                var rowsWritten = 0;
                async Task<bool> WriteLineAsync(string line)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    bytesWritten += (long)Encoding.UTF8.GetByteCount(line) + Encoding.UTF8.GetByteCount(csvWriter.NewLine);
                    if (bytesWritten > MaxFileBytes)
                        return false;
                    await csvWriter.WriteLineAsync(line.AsMemory(), cancellationToken);
                    return true;
                }

                if (!await WriteLineAsync(string.Join(",", columns.Select(column => EscapeCsv(column.Title)))))
                    return Result<ExportFile>.Failure(DataTableErrors.ExportLimitExceeded());

                if (record.AllFiltered)
                {
                    var exportPageSize = Math.Min(definition.MaxPageSize, 100);
                    if (exportPageSize < 1)
                    {
                        exportPageSize = 1;
                    }

                    var pageNumber = 1;
                    while (true)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var pageRequest = new DataTableQueryRequestDto
                        {
                            Page = pageNumber,
                            PageSize = exportPageSize,
                            Search = baseQuery.Search,
                            Sorting = sorting,
                            Filters = filters,
                            FilterGroup = filterGroup
                        };

                        var pageResult = await provider.ExecuteAsync(pageRequest, definition, cancellationToken);
                        if (!pageResult.TryGetValue(out var page) || page is null)
                        {
                            return Result<ExportFile>.Failure(DataTableErrors.ExportDataReadFailed());
                        }

                        if (page.TotalCount > MaxRows)
                            return Result<ExportFile>.Failure(DataTableErrors.ExportLimitExceeded());

                        foreach (var row in page.Items)
                        {
                            if (++rowsWritten > MaxRows || !await WriteLineAsync(BuildLine(columns, row)))
                                return Result<ExportFile>.Failure(DataTableErrors.ExportLimitExceeded());
                        }

                        if (pageNumber >= page.TotalPages || page.Items.Count == 0)
                        {
                            break;
                        }

                        pageNumber++;
                    }
                }
                else
                {
                    var pageResult = await provider.ExecuteAsync(baseQuery, definition, cancellationToken);
                    if (!pageResult.TryGetValue(out var page) || page is null)
                    {
                        return Result<ExportFile>.Failure(DataTableErrors.ExportDataReadFailed());
                    }

                    foreach (var row in page.Items)
                    {
                        if (++rowsWritten > MaxRows || !await WriteLineAsync(BuildLine(columns, row)))
                            return Result<ExportFile>.Failure(DataTableErrors.ExportLimitExceeded());
                    }
                }

                await csvWriter.FlushAsync(cancellationToken);
            }

            var completeResult = await fileWriter.CompleteAsync(cancellationToken);
            if (!completeResult.TryGetValue(out var filePath) || string.IsNullOrWhiteSpace(filePath))
            {
                completeResult.TryGetError(out var completeError);
                return Result<ExportFile>.Failure(completeError);
            }

            return Result<ExportFile>.Success(new ExportFile(filePath, fileName));
        }
    }

    private static string BuildLine(
        IReadOnlyList<DataTableColumnDefinitionDto> columns,
        Dictionary<string, object> row)
    {
        var values = new List<string>(columns.Count);
        foreach (var column in columns)
        {
            var value = GetRowValue(row, column.Key);
            values.Add(EscapeCsv(FormatValue(value), value is not (byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)));
        }

        return string.Join(",", values);
    }

    private static object? GetRowValue(Dictionary<string, object> row, string key)
    {
        if (row.TryGetValue(key, out var value))
        {
            return value;
        }

        foreach (var pair in row)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }

    private static string FormatValue(object? value) => value switch
    {
        null => string.Empty,
        DBNull => string.Empty,
        DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static string EscapeCsv(string? value, bool neutralize = true)
    {
        var text = value ?? string.Empty;
        var trimmed = text.TrimStart();
        if (neutralize && ((text.Length > 0 && text[0] is '\t' or '\r' or '\n')
            || (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@' or '＝' or '＋' or '－' or '＠')))
        {
            text = "'" + text;
        }
        if (text.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private sealed record ExportFile(string FilePath, string FileName);
}
