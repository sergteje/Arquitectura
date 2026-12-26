using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using Sylvan.Data.Csv;
using Sylvan.Data.Excel;

namespace BuildingBlocks.Infrastructure.Importing;

/// <summary>
/// Sequential import readers. Expected invalid input yields a terminal failure Result.
/// The caller retains stream ownership, including on failure or cancellation.
/// A downstream commit requires the entire enumeration to finish without a failure.
/// </summary>
public static class ImportFileReader
{
    /// <summary>Read strict UTF-8 CSV (optional BOM), preserving raw strings and logical record numbers.</summary>
    public static IAsyncEnumerable<Result<ImportedRow>> ReadCsvAsync(
        Stream? input, ImportReadLimits? limits = null, char delimiter = ',',
        CancellationToken cancellationToken = default) =>
        ReadSafelyAsync(ReadCsvCoreAsync(input, limits, delimiter), false, cancellationToken);

    /// <summary>Read all sheets in a data-only XLSX package. Requires a seekable stream at position zero.</summary>
    public static IAsyncEnumerable<Result<ImportedRow>> ReadXlsxAsync(
        Stream? input, ImportReadLimits? limits = null, CancellationToken cancellationToken = default) =>
        ReadSafelyAsync(ReadXlsxCoreAsync(input, limits), true, cancellationToken);

    private static async IAsyncEnumerable<Result<ImportedRow>> ReadSafelyAsync(
        IAsyncEnumerable<Result<ImportedRow>> source, bool xlsx,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var cursor = source.GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            Result<ImportedRow> row;
            try
            {
                if (!await cursor.MoveNextAsync().ConfigureAwait(false)) break;
                row = cursor.Current;
            }
            catch (ImportStreamException error)
            {
                // A Stream returns bytes, not Result. Translate only our explicit input rejections.
                row = Fail(error.Error);
            }
            catch (CsvRecordTooLargeException) when (!xlsx)
            {
                row = Fail(ImportErrors.LimitExceeded());
            }
            catch (Exception error) when (!xlsx && error is CsvFormatException or DecoderFallbackException)
            {
                row = Fail(ImportErrors.MalformedCsv());
            }
            catch (Exception error) when (xlsx &&
                error is InvalidDataException or XmlException or EndOfStreamException or FormatException or OverflowException or InvalidCastException)
            {
                // Explicit parser/decompression/XML/conversion errors from a malformed workbook.
                // Do not turn arbitrary I/O, cancellation or internal programming faults into validation.
                row = Fail(ImportErrors.MalformedXlsx());
            }

            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
            if (row.IsFailure) yield break;
        }
    }

    private static async IAsyncEnumerable<Result<ImportedRow>> ReadCsvCoreAsync(
        Stream? input, ImportReadLimits? limits, char delimiter,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input is null || !input.CanRead || delimiter is not (',' or ';' or '\t'))
        {
            yield return Fail(ImportErrors.InvalidInput());
            yield break;
        }
        var budget = new Budget(limits ?? new(), cancellationToken);
        var validation = budget.Limits.Validate();
        if (validation.TryGetError(out var validationError))
        {
            yield return Fail(validationError);
            yield break;
        }

        using var bounded = new ImportInputStream(input, budget.Limits.MaxInputBytes, false, cancellationToken, rejectNul: true);
        using var text = new StreamReader(bounded, new UTF8Encoding(true, true), false, leaveOpen: true);
        using var reader = await CsvDataReader.CreateAsync(text, new CsvDataReaderOptions
        {
            HasHeaders = false,
            Delimiter = delimiter,
            Comment = '\0',
            CsvStyle = CsvStyle.Standard,
            OwnsReader = false,
            BufferSize = Math.Min(4096, budget.Limits.MaxRecordChars),
            MaxBufferSize = budget.Limits.MaxRecordChars,
        }, cancellationToken).ConfigureAwait(false);

        long row = 0;
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var count = reader.RowFieldCount;
            var admitted = budget.StartRow(count);
            if (admitted.TryGetError(out var admittedError))
            {
                yield return Fail(admittedError);
                yield break;
            }
            var cells = new object?[count];
            for (var index = 0; index < count; index++)
                cells[index] = reader.GetString(index);
            var values = budget.ValidateValues(cells, false);
            if (values.TryGetError(out var valuesError))
            {
                yield return Fail(valuesError);
                yield break;
            }
            yield return Result<ImportedRow>.Success(new ImportedRow(null, ++row, Array.AsReadOnly(cells)));
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async IAsyncEnumerable<Result<ImportedRow>> ReadXlsxCoreAsync(
        Stream? input, ImportReadLimits? limits,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input is null || !input.CanRead || !input.CanSeek || input.Position != 0)
        {
            yield return Fail(ImportErrors.InvalidInput());
            yield break;
        }

        var budget = new Budget(limits ?? new(), cancellationToken);
        var validation = budget.Limits.Validate();
        if (validation.TryGetError(out var validationError))
        {
            yield return Fail(validationError);
            yield break;
        }
        if (input.Length > budget.Limits.MaxInputBytes)
        {
            yield return Fail(ImportErrors.LimitExceeded());
            yield break;
        }
        using var bounded = new ImportInputStream(input, budget.Limits.MaxInputBytes, true, cancellationToken);
        var package = XlsxPackageGuard.Validate(bounded, budget.Limits, cancellationToken);
        if (package.TryGetError(out var packageError))
        {
            yield return Fail(packageError);
            yield break;
        }

        bounded.Position = 0;
        using var reader = ExcelDataReader.Create(bounded, ExcelWorkbookType.ExcelXml, new ExcelDataReaderOptions
        {
            Schema = ExcelSchema.NoHeaders,
            ReadHiddenWorksheets = true,
            ReadHiddenRows = true,
            IgnoreEmptyTrailingRows = false,
        });

        do
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var count = reader.RowFieldCount;
                var admitted = budget.StartRow(count);
                if (admitted.IsFailure || reader.RowNumber > budget.Limits.MaxRows)
                {
                    yield return Fail(ImportErrors.LimitExceeded());
                    yield break;
                }
                var cells = new object?[count];
                for (var index = 0; index < count; index++)
                {
                    var cell = ReadExcelCell(reader, index);
                    if (!cell.TryGetValue(out var value, out var error))
                    {
                        yield return Fail(error);
                        yield break;
                    }
                    cells[index] = value;
                }
                var values = budget.ValidateValues(cells, true);
                if (values.TryGetError(out var valuesError))
                {
                    yield return Fail(valuesError);
                    yield break;
                }
                yield return Result<ImportedRow>.Success(new ImportedRow(reader.WorksheetName, reader.RowNumber, Array.AsReadOnly(cells)));
            }
            cancellationToken.ThrowIfCancellationRequested();
        } while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static Result<object?> ReadExcelCell(ExcelDataReader reader, int index)
    {
        try
        {
            var value = reader.GetExcelValue(index);
            if (value is ExcelErrorCode) return Result<object?>.Failure(ImportErrors.CellError());
            return Result<object?>.Success(value switch
            {
                DBNull => null,
                double when reader.GetFormat(index)?.Kind == FormatKind.Date => reader.GetDateTime(index),
                double when reader.GetFormat(index)?.Kind == FormatKind.Time => reader.GetFieldValue<TimeSpan>(index),
                _ => value,
            });
        }
        catch (IndexOutOfRangeException)
        {
            // Sylvan indexes workbook style/shared-string arrays with file-supplied values.
            // Classify that format failure only at this exact external cell-access boundary.
            return Result<object?>.Failure(ImportErrors.MalformedXlsx());
        }
    }

    private static Result<ImportedRow> Fail(Error error) => Result<ImportedRow>.Failure(error);

    private sealed class Budget(ImportReadLimits limits, CancellationToken token)
    {
        private long _rows, _cells;
        internal ImportReadLimits Limits { get; } = limits;

        internal Result StartRow(int count)
        {
            token.ThrowIfCancellationRequested();
            if (++_rows > Limits.MaxRows || count > Limits.MaxColumns || count > Limits.MaxCells - _cells)
                return Result.Failure(ImportErrors.LimitExceeded());
            _cells += count;
            return Result.Success();
        }

        internal Result ValidateValues(object?[] cells, bool xlsx)
        {
            long length = 0;
            foreach (var cell in cells)
            {
                if (cell is not string value) continue;
                length += value.Length;
                if (value.Contains('\0'))
                    return Result.Failure(xlsx ? ImportErrors.MalformedXlsx() : ImportErrors.MalformedCsv());
                if (value.Length > Limits.MaxCellChars || length > Limits.MaxRecordChars)
                    return Result.Failure(ImportErrors.LimitExceeded());
            }
            return Result.Success();
        }
    }
}
