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

    /// <summary>Executes the export request and writes the CSV file.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    [BackgroundJobRetry(Attempts = 0)]
    [DisableConcurrentJobExecution(300)]
    public async Task ExecuteAsync(Guid requestId, int userId)
    {
        var cancellationToken = CancellationToken.None;

        var recordResult = await repository.GetExportRequestAsync(userId, requestId, cancellationToken);
        if (!recordResult.TryGetValue(out var record) || record is null)
        {
            logger.LogWarning("Export request {RequestId} was not found for user {UserId}.", requestId, userId);
            return;
        }

        if (record.Status is "Completed" or "Failed")
        {
            logger.LogInformation(
                "Export request {RequestId} is already in terminal state {Status}.",
                requestId,
                record.Status);
            return;
        }

        var started = (await repository.CompleteExportRequestAsync(
            requestId,
            "Processing",
            null,
            null,
            null,
            cancellationToken)).IsSuccess;
        if (!started)
        {
            logger.LogWarning("Export request {RequestId} could not be marked as processing.", requestId);
            return;
        }

        try
        {
            var outcome = await RunAsync(record, cancellationToken);
            if (outcome.TryGetValue(out var export) && export is not null)
            {
                if (!(await repository.CompleteExportRequestAsync(
                        requestId,
                        "Completed",
                        export.FilePath,
                        export.FileName,
                        null,
                        cancellationToken)).IsSuccess)
                {
                    logger.LogWarning("Export request {RequestId} could not be marked as completed.", requestId);
                }

                return;
            }

            outcome.TryGetError(out var error);
            if (!(await repository.CompleteExportRequestAsync(
                    requestId,
                    "Failed",
                    null,
                    null,
                    error.Message ?? DataTableErrors.ExportRequestInvalid().Message,
                    cancellationToken)).IsSuccess)
            {
                logger.LogWarning("Export request {RequestId} could not be marked as failed.", requestId);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Export request {RequestId} failed unexpectedly.", requestId);
            if (!(await repository.CompleteExportRequestAsync(
                    requestId,
                    "Failed",
                    null,
                    null,
                    DataTableErrors.ExportFailed().Message,
                    cancellationToken)).IsSuccess)
            {
                logger.LogWarning("Export request {RequestId} could not be marked as failed.", requestId);
            }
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
                await csvWriter.WriteLineAsync(string.Join(",", columns.Select(column => EscapeCsv(column.Title))));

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

                        foreach (var row in page.Items)
                        {
                            await csvWriter.WriteLineAsync(BuildLine(columns, row));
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
                        await csvWriter.WriteLineAsync(BuildLine(columns, row));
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
