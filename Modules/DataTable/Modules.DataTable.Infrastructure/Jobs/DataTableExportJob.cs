using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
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
using ResulTus.Extensions;
using Modules.DataTable.Scoped;
using SpreadCheetah;
using SpreadCheetah.Styling;

namespace Modules.DataTable.Infrastructure.Jobs;

/// <summary>Background job that writes a CSV or XLSX export from a grid provider.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
/// <param name="fileStorage">The storage for streaming and reading export files.</param>
/// <param name="logger">The logger.</param>
public sealed class DataTableExportJob(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry,
    IExportFileStorage fileStorage,
    ILogger<DataTableExportJob> logger, ILabRequestGridRepository? scopedRepository = null, ILabRequestGridProvider? scopedProvider = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxRows = 100_000;
    private const int MaxFileBytes = 128 * 1024 * 1024;
    private const int MaxExcelColumns = 16_384;
    private const int MaxExcelTextLength = 32_767;
    private static readonly DateTime FirstExcelDate = new(1900, 3, 1);

    /// <summary>Compatibility entry point for jobs persisted before cancellation support was introduced.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    [BackgroundJobRetry(Attempts = 0)]
    [DisableConcurrentJobExecution(300)]
    public Task ExecuteAsync(Guid requestId, int userId) => ExecuteAsync(requestId, userId, CancellationToken.None);

    /// <summary>Executes the export request and writes the requested file.</summary>
    /// <param name="requestId">The export request identifier.</param>
    /// <param name="userId">The owner user identifier.</param>
    /// <param name="cancellationToken">The worker cancellation token.</param>
    [BackgroundJobRetry(Attempts = 0)]
    [DisableConcurrentJobExecution(300)]
    public async Task ExecuteAsync(Guid requestId, int userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Preserve lookup precedence: the primary result is observed even if cancellation arrives after dispatch.
        var recordResult = await repository.GetExportRequestAsync(userId, requestId, cancellationToken)
            .RecoverResultAsync(async (error, _) => scopedRepository is not null && error.Code == "EXPORT_NOT_FOUND"
                ? await scopedRepository.ResolveWorkerExportAsync(userId, requestId, cancellationToken)
                : Result<ExportRequestRecord>.Failure(error));
        if (!recordResult.TryGetValue(out var record) || record is null)
        {
            if (recordResult.TryGetError(out var lookupError) && lookupError.Code == "EXPORT_NOT_FOUND")
            {
                logger.LogWarning("Export request {RequestId} was not found for user {UserId}.", requestId, userId);
                return;
            }

            throw new InvalidOperationException("Export request lookup failed.");
        }

        if (record.Status == "Failed" && record.OrganizationId is not null)
            return; // A scoped terminal domain failure is not an exceptional retry.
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

        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var attempt = DurableJobTrace.StartConsumer("datatable.export.consume", record.TraceParent);
            await ExecuteClaimedAsync(requestId, record, executionId, cancellationToken);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    private async Task ExecuteClaimedAsync(Guid requestId, ExportRequestRecord record, Guid executionId, CancellationToken cancellationToken)
    {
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
            if(record.OrganizationId is null) logger.LogError(exception, "Export request {RequestId} failed unexpectedly.", requestId);
            else logger.LogError("Scoped export request {RequestId} failed unexpectedly.",requestId);
            outcome = Result<ExportFile>.Failure(DataTableErrors.ExportFailed());
        }

        if (outcome.TryGetValue(out var export) && export is not null)
        {
            // An ambiguous state write must not be overwritten as Failed. The dispatcher
            // can recover the same request; storage only publishes one immutable complete file.
            var completion=await TryPersistStateAsync(requestId,executionId,"Completed",export.FilePath,export.FileName,null);
            // Only a definitive SQL outcome that this exact lease was atomically failed permits deleting
            // its immutable file. Ambiguous writes and competing/expired leases retain recovery semantics.
            if(record.OrganizationId is not null && completion.TryGetError(out var revoked)
                && revoked.Code=="ORGANIZATION_FORBIDDEN")
            {
                using var discardTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var discarded=await fileStorage.DiscardScopedPublishedAsync(export.FileName,discardTimeout.Token);
                if(!discarded.IsSuccess)logger.LogWarning("Revoked scoped export {RequestId} file awaits bounded cleanup.",requestId);
                return;
            }
            EnsurePersisted(completion,requestId,"Completed");
            return;
        }

        outcome.TryGetError(out var error);
        await PersistStateAsync(requestId, executionId, "Failed", null, null,
            record.OrganizationId is null ? error.Message ?? DataTableErrors.ExportRequestInvalid().Message
                : "Scoped export could not be completed.");
        if(record.OrganizationId is not null) return;
        throw new InvalidOperationException("Export execution failed.");
    }

    private async Task PersistStateAsync(Guid requestId,Guid executionId,string status,string? filePath,string? fileName,string? errorMessage)
    {
        var result=await TryPersistStateAsync(requestId,executionId,status,filePath,fileName,errorMessage);
        EnsurePersisted(result,requestId,status);
    }

    private async Task<Result> TryPersistStateAsync(Guid requestId,Guid executionId,string status,string? filePath,string? fileName,string? errorMessage)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return await repository.CompleteExportRequestAsync(requestId,executionId,status,filePath,fileName,errorMessage,timeout.Token);
    }

    private void EnsurePersisted(Result result,Guid requestId,string status)
    {
        if(!result.IsSuccess)
        {
            logger.LogError("Export request {RequestId} could not be marked as {Status}.",requestId,status);
            throw new InvalidOperationException("Export state persistence failed.");
        }
    }

    private async Task<Result<ExportFile>> RunAsync(ExportRequestRecord record, CancellationToken cancellationToken)
    {
        if (!DataTableExportFormats.IsSupported(record.Format))
            return Result<ExportFile>.Failure(DataTableErrors.ExportRequestInvalid());

        LabRequestGridAccess? access=null;
        Result<DataTableDefinitionDto> definitionResult;
        if(record.OrganizationId is { } organizationId)
        {
            if(scopedRepository is null || scopedProvider is null || record.ActorUserId is not { } actor
                || !LabRequestGridPolicy.IsValid((LabRequestGridAccessMask)record.AccessMask)
                || record.TableKey!=LabRequestGridPolicy.TableKey)
                return Result<ExportFile>.Failure(LabRequestGridErrors.Forbidden());
            var scoped=await scopedRepository.GetDefinitionAsync(organizationId,actor,(LabRequestGridAccessMask)record.AccessMask,cancellationToken);
            if(!scoped.TryGetValue(out var scope,out var error)||scope is null)
                return Result<ExportFile>.Failure(error);
            access=scope.Access;
            definitionResult=Result<DataTableDefinitionDto>.Success(scope.Definition);
        }
        else definitionResult=await repository.GetDefinitionAsync(record.TableKey,cancellationToken);
        return await definitionResult.MapError(_ => DataTableErrors.ExportDefinitionNotFound())
            .Ensure(definition => definition is not null && definition.Columns.Count > 0, () => DataTableErrors.ExportDefinitionNotFound())
            .Ensure(definition => definition.Capabilities.Export, () => DataTableErrors.ExportNotSupported())
            .Match(definition => RunDefinitionAsync(record, definition, access, cancellationToken),
                error => Task.FromResult(Result<ExportFile>.Failure(error)));
    }

    private async Task<Result<ExportFile>> RunDefinitionAsync(ExportRequestRecord record, DataTableDefinitionDto definition,
        LabRequestGridAccess? access, CancellationToken cancellationToken)
    {
        var provider = access is null ? providerRegistry.Resolve(record.TableKey) : null;
        if (access is null && provider is null)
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

        if ((access is null ? DataTableQueryRules.Validate(baseQuery,definition) :
            LabRequestGridQueryRules.Validate(baseQuery,definition,access)) is Error validationError)
        {
            return Result<ExportFile>.Failure(validationError);
        }

        var columns = definition.Columns.OrderBy(column => column.Order).ToList();
        var safeKey = new string(record.TableKey.Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrEmpty(safeKey))
        {
            safeKey = "export";
        }

        var fileName = $"{safeKey}-{record.RequestId:N}.{record.Format}";
        cancellationToken.ThrowIfCancellationRequested();
        if (fileStorage.FindPublished(fileName) is { } publishedPath)
            return Result<ExportFile>.Success(new ExportFile(publishedPath, fileName));

        var openResult = await fileStorage.OpenWriteAsync(fileName, cancellationToken);
        if (!openResult.TryGetValue(out var fileWriter) || fileWriter is null)
        {
            openResult.TryGetError(out var openError);
            return Result<ExportFile>.Failure(openError);
        }

        async Task<Result> WriteRowsAsync(Func<Dictionary<string, object>, Task<bool>> writeRow)
        {
            var rowsWritten = 0;
            var pageSize = record.AllFiltered ? Math.Max(1, Math.Min(definition.MaxPageSize, 100)) : baseQuery.PageSize;
            var pageNumber = record.AllFiltered ? 1 : baseQuery.Page;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pageRequest = new DataTableQueryRequestDto
                {
                    Page = pageNumber,
                    PageSize = pageSize,
                    Search = baseQuery.Search,
                    Sorting = sorting,
                    Filters = filters,
                    FilterGroup = filterGroup
                };
                var pageResult = access is null ? await provider!.ExecuteAsync(pageRequest,definition,cancellationToken)
                    : await scopedProvider!.ExecuteAsync(access,pageRequest,definition,cancellationToken);
                if (!pageResult.TryGetValue(out var page) || page is null)
                    return Result.Failure(DataTableErrors.ExportDataReadFailed());

                if (record.AllFiltered && page.TotalCount > MaxRows)
                    return Result.Failure(DataTableErrors.ExportLimitExceeded());

                foreach (var row in page.Items)
                {
                    if (++rowsWritten > MaxRows || !await writeRow(row))
                        return Result.Failure(DataTableErrors.ExportLimitExceeded());
                }

                if (!record.AllFiltered || pageNumber >= page.TotalPages || page.Items.Count == 0)
                    return Result.Success();
                pageNumber++;
            }
        }

        await using (fileWriter)
        {
            var renderResult = record.Format == DataTableExportFormats.Xlsx
                ? await WriteXlsxAsync(fileWriter.Content, columns, WriteRowsAsync, cancellationToken)
                : await WriteCsvAsync(fileWriter.Content, columns, WriteRowsAsync, cancellationToken);
            return await renderResult.Match(async () =>
            {
                // Revalidate the immutable demand immediately before publication; SQL completion checks again.
                var authorization = access is null ? Result.Success() : (await scopedRepository!.GetDefinitionAsync(
                    access.OrganizationId, access.ActorUserId, access.Required, cancellationToken)).ToUnitResult();
                return await authorization.Match(async () =>
                {
                    var completeResult = await fileWriter.CompleteAsync(cancellationToken);
                    if (!completeResult.TryGetValue(out var filePath) || string.IsNullOrWhiteSpace(filePath))
                    {
                        completeResult.TryGetError(out var completeError);
                        return Result<ExportFile>.Failure(completeError);
                    }
                    return Result<ExportFile>.Success(new ExportFile(filePath, fileName));
                }, error => Task.FromResult(Result<ExportFile>.Failure(error)));
            }, error => Task.FromResult(Result<ExportFile>.Failure(error)));
        }
    }

    private static async Task<Result> WriteCsvAsync(
        Stream stream,
        IReadOnlyList<DataTableColumnDefinitionDto> columns,
        Func<Func<Dictionary<string, object>, Task<bool>>, Task<Result>> writeRows,
        CancellationToken cancellationToken)
    {
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);
        long bytesWritten = 0;
        async Task<bool> WriteLineAsync(string line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytesWritten += (long)Encoding.UTF8.GetByteCount(line) + Encoding.UTF8.GetByteCount(writer.NewLine);
            if (bytesWritten > MaxFileBytes)
                return false;
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
            return true;
        }

        if (!await WriteLineAsync(string.Join(",", columns.Select(column => EscapeCsv(column.Title)))))
            return Result.Failure(DataTableErrors.ExportLimitExceeded());

        var result = await writeRows(row => WriteLineAsync(BuildLine(columns, row)));
        if (result.IsSuccess)
            await writer.FlushAsync(cancellationToken);
        return result;
    }

    private static async Task<Result> WriteXlsxAsync(
        Stream stream,
        IReadOnlyList<DataTableColumnDefinitionDto> columns,
        Func<Func<Dictionary<string, object>, Task<bool>>, Task<Result>> writeRows,
        CancellationToken cancellationToken)
    {
        if (columns.Count > MaxExcelColumns)
            return Result.Failure(DataTableErrors.ExportLimitExceeded());

        try
        {
            // XLSX has both a compressed byte limit and a logical input budget so highly compressible
            // values cannot expand an export without bound. No complete workbook is held in memory.
            using var bounded = new ExportSizeLimitedStream(stream);
            await using var spreadsheet = await Spreadsheet.CreateNewAsync(bounded,
                new SpreadCheetahOptions { PreserveStringWhitespace = true, WriteCellReferenceAttributes = true },
                cancellationToken);
            var headerStyle = spreadsheet.AddStyle(new Style { Font = { Bold = true } });
            var dateStyle = spreadsheet.AddStyle(new Style { Format = NumberFormat.Custom("yyyy-mm-dd") });
            await spreadsheet.StartWorksheetAsync("Data", token: cancellationToken);
            var cells = new Cell[columns.Count];
            long inputBytes = 0;
            bool Charge(string value)
            {
                inputBytes += (long)Encoding.UTF8.GetByteCount(value) + 1;
                return value.Length <= MaxExcelTextLength && inputBytes <= MaxFileBytes;
            }

            for (var index = 0; index < columns.Count; index++)
            {
                var title = columns[index].Title;
                if (!Charge(title))
                    return Result.Failure(DataTableErrors.ExportLimitExceeded());
                cells[index] = new Cell(EncodeExcelText(title), headerStyle);
            }
            await spreadsheet.AddRowAsync(cells, cancellationToken);

            var result = await writeRows(async row =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var index = 0; index < columns.Count; index++)
                {
                    var column = columns[index];
                    var value = GetRowValue(row, column.Key);
                    var text = value is DateOnly date ? date.ToString("O", CultureInfo.InvariantCulture) : FormatValue(value);
                    if (!Charge(text))
                        return false;
                    cells[index] = ToExcelCell(value, text, column.DataType, dateStyle);
                }
                await spreadsheet.AddRowAsync(cells, cancellationToken);
                return true;
            });
            if (result.IsSuccess)
                await spreadsheet.FinishAsync(cancellationToken);
            return result;
        }
        catch (ExportSizeExceededException)
        {
            return Result.Failure(DataTableErrors.ExportLimitExceeded());
        }
    }

    private static Cell ToExcelCell(object? value, string text, string dataType, StyleId dateStyle) => value switch
    {
        null or DBNull => new Cell((string?)null),
        bool boolean => new Cell(boolean),
        byte or sbyte or short or ushort or int or uint => new Cell(Convert.ToInt64(value, CultureInfo.InvariantCulture)),
        // Excel retains at most 15 significant decimal digits; retain exact larger values as text.
        long number when number is >= -999_999_999_999_999L and <= 999_999_999_999_999L => new Cell(number),
        ulong number when number <= 999_999_999_999_999UL => new Cell((long)number),
        decimal number when decimal.TryParse(number.ToString("G15", CultureInfo.InvariantCulture),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var rounded) && rounded == number => new Cell(number),
        float number when float.IsFinite(number) => new Cell(number),
        double number when double.IsFinite(number) && (number == 0 || Math.Abs(number) is >= 2.2250738585072014E-308 and <= 9.99999999999999E307)
            && double.TryParse(number.ToString("G15", CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var rounded) && rounded == number => new Cell(number),
        DateOnly date when date >= DateOnly.FromDateTime(FirstExcelDate) => new Cell(date.ToDateTime(TimeOnly.MinValue), dateStyle),
        DateTime date when date >= FirstExcelDate && date.TimeOfDay == TimeSpan.Zero
            && string.Equals(dataType, "date", StringComparison.OrdinalIgnoreCase) => new Cell(date, dateStyle),
        // Excel cannot represent a timezone or arbitrary subsecond precision; keep those as ISO text.
        DateTime date when date >= FirstExcelDate && date.Kind == DateTimeKind.Unspecified
            && date.Ticks % TimeSpan.TicksPerSecond == 0 => new Cell(date),
        _ => new Cell(EncodeExcelText(text)) // Explicit string cell, never a Formula or inferred expression.
    };

    // SpreadsheetML uses _xHHHH_ for XML-incompatible characters. Escape literal markers
    // as well, so they cannot be decoded into different text by the spreadsheet reader.
    // SpreadCheetah strips XML-invalid control characters rather than encoding them.
    private static string EncodeExcelText(string value)
    {
        StringBuilder? builder = null;
        for (var index = 0; index < value.Length; index++)
        {
            var c = value[index];
            var literalMarker = c == '_' && index + 6 < value.Length && value[index + 1] == 'x'
                && Uri.IsHexDigit(value[index + 2]) && Uri.IsHexDigit(value[index + 3])
                && Uri.IsHexDigit(value[index + 4]) && Uri.IsHexDigit(value[index + 5]) && value[index + 6] == '_';
            var standaloneSurrogate = char.IsHighSurrogate(c)
                ? index + 1 == value.Length || !char.IsLowSurrogate(value[index + 1])
                : char.IsLowSurrogate(c) && (index == 0 || !char.IsHighSurrogate(value[index - 1]));
            if (literalMarker || standaloneSurrogate || c is '\r' or < '\t' or '\v' or '\f' or >= '\x0e' and <= '\x1f' or '\ufffe' or '\uffff')
            {
                if (builder is null)
                {
                    builder = new StringBuilder(value.Length);
                    builder.Append(value.AsSpan(0, index));
                }
                builder.Append("_x").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture)).Append('_');
            }
            else
                builder?.Append(c);
        }
        return builder?.ToString() ?? value;
    }

    private sealed class ExportSizeExceededException : IOException { }

    /// <summary>A forward-only counting stream that leaves the underlying export writer open.</summary>
    private sealed class ExportSizeLimitedStream(Stream inner) : Stream
    {
        private long _written;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Charge(buffer.Length);
            inner.Write(buffer);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Charge(buffer.Length);
            return inner.WriteAsync(buffer, cancellationToken);
        }

        private void Charge(int bytes)
        {
            if (_written + bytes > MaxFileBytes)
                throw new ExportSizeExceededException();
            _written += bytes;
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
