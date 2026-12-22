using System.Globalization;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
/// <param name="options">The export options.</param>
/// <param name="logger">The logger.</param>
public sealed class DataTableExportJob(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry,
    IOptions<DataTableExportOptions> options,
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
        if (!TryRead(recordResult, out var record))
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

        var started = Succeeded(await repository.CompleteExportRequestAsync(
            requestId,
            "Processing",
            null,
            null,
            null,
            cancellationToken));
        if (!started)
        {
            logger.LogWarning("Export request {RequestId} could not be marked as processing.", requestId);
            return;
        }

        try
        {
            var outcome = await RunAsync(record, cancellationToken);
            if (outcome.Error is { } error)
            {
                if (!Succeeded(await repository.CompleteExportRequestAsync(
                        requestId,
                        "Failed",
                        null,
                        null,
                        error,
                        cancellationToken)))
                {
                    logger.LogWarning("Export request {RequestId} could not be marked as failed.", requestId);
                }

                return;
            }

            if (!Succeeded(await repository.CompleteExportRequestAsync(
                    requestId,
                    "Completed",
                    outcome.FilePath,
                    outcome.FileName,
                    null,
                    cancellationToken)))
            {
                logger.LogWarning("Export request {RequestId} could not be marked as completed.", requestId);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Export request {RequestId} failed unexpectedly.", requestId);
            if (!Succeeded(await repository.CompleteExportRequestAsync(
                    requestId,
                    "Failed",
                    null,
                    null,
                    "Export failed.",
                    cancellationToken)))
            {
                logger.LogWarning("Export request {RequestId} could not be marked as failed.", requestId);
            }
        }
    }

    private static bool Succeeded(Result result) => result.Match(() => true, _ => false);

    private async Task<JobOutcome> RunAsync(ExportRequestRecord record, CancellationToken cancellationToken)
    {
        if (!TryRead(await repository.GetDefinitionAsync(record.TableKey, cancellationToken), out var definition)
            || definition.Columns.Count == 0)
        {
            return JobOutcome.Failed("Table definition not found.");
        }

        if (!definition.Capabilities.Export)
        {
            return JobOutcome.Failed("Export is not enabled for this table.");
        }

        var provider = providerRegistry.Resolve(record.TableKey);
        if (provider is null)
        {
            return JobOutcome.Failed("Table definition not found.");
        }

        List<DataTableFilterDto> filters;
        List<DataTableSortDto> sorting;
        try
        {
            filters = string.IsNullOrWhiteSpace(record.FiltersJson)
                ? []
                : JsonSerializer.Deserialize<List<DataTableFilterDto>>(record.FiltersJson, JsonOptions) ?? [];
            sorting = string.IsNullOrWhiteSpace(record.SortingJson)
                ? []
                : JsonSerializer.Deserialize<List<DataTableSortDto>>(record.SortingJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return JobOutcome.Failed("The export request is invalid.");
        }

        var baseQuery = new DataTableQueryRequestDto
        {
            Page = record.Page ?? 1,
            PageSize = record.PageSize ?? definition.DefaultPageSize,
            Search = record.Search,
            Sorting = sorting,
            Filters = filters
        };

        if (DataTableQueryRules.Validate(baseQuery, definition) is Error validationError)
        {
            return JobOutcome.Failed(validationError.Message ?? "The export request is invalid.");
        }

        var columns = definition.Columns.OrderBy(column => column.Order).ToList();
        var directory = string.IsNullOrWhiteSpace(options.Value.OutputDirectory)
            ? Path.Combine(Path.GetTempPath(), "arquitectura-exports")
            : options.Value.OutputDirectory;
        var safeKey = new string(record.TableKey.Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrEmpty(safeKey))
        {
            safeKey = "export";
        }

        var fileName = $"{safeKey}-{record.RequestId:N}.csv";
        var filePath = Path.Combine(directory, fileName);
        Directory.CreateDirectory(directory);

        await using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await writer.WriteLineAsync(string.Join(",", columns.Select(column => EscapeCsv(column.Title))));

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
                    Filters = filters
                };

                if (!TryRead(await provider.ExecuteAsync(pageRequest, cancellationToken), out var page))
                {
                    return JobOutcome.Failed("Reading the export data failed.");
                }

                foreach (var row in page.Items)
                {
                    await writer.WriteLineAsync(BuildLine(columns, row));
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
            if (!TryRead(await provider.ExecuteAsync(baseQuery, cancellationToken), out var page))
            {
                return JobOutcome.Failed("Reading the export data failed.");
            }

            foreach (var row in page.Items)
            {
                await writer.WriteLineAsync(BuildLine(columns, row));
            }
        }

        await writer.FlushAsync(cancellationToken);
        return new JobOutcome(filePath, fileName, null);
    }

    private static bool TryRead<T>(Result<T> result, out T value)
    {
        T? captured = default;
        var succeeded = result.Match(
            success =>
            {
                captured = success;
                return true;
            },
            _ => false);

        value = captured!;
        return succeeded;
    }

    private static string BuildLine(
        IReadOnlyList<DataTableColumnDefinitionDto> columns,
        Dictionary<string, object> row)
    {
        var values = new List<string>(columns.Count);
        foreach (var column in columns)
        {
            values.Add(EscapeCsv(FormatValue(GetRowValue(row, column.Key))));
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

    private static string EscapeCsv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return text;
        }

        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private sealed record JobOutcome(string? FilePath, string? FileName, string? Error)
    {
        public static JobOutcome Failed(string error) => new(null, null, error);
    }
}
