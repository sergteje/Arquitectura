using System.Runtime.CompilerServices;
using System.Text;
using Sylvan.Data.Csv;
using Sylvan.Data.Excel;

namespace BuildingBlocks.Infrastructure.Importing;

/// <summary>
/// Sequential import readers. The caller retains stream ownership, including on failure or cancellation.
/// The enumeration must complete successfully before any downstream commit.
/// </summary>
public static class ImportFileReader
{
    /// <summary>Read strict UTF-8 CSV (optional BOM), preserving raw strings and logical record numbers.</summary>
    public static async IAsyncEnumerable<ImportedRow> ReadCsvAsync(
        Stream input, ImportReadLimits? limits = null, char delimiter = ',',
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var budget = new Budget(input, limits, cancellationToken);
        if (delimiter is not (',' or ';' or '\t'))
            throw new ArgumentOutOfRangeException(nameof(delimiter));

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
            budget.StartRow(count);
            var cells = new object?[count];
            for (var index = 0; index < count; index++)
                cells[index] = reader.GetString(index);
            budget.ValidateValues(cells);
            yield return new ImportedRow(null, ++row, Array.AsReadOnly(cells));
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Read all sheets in a data-only XLSX package. Requires a seekable stream at position zero.</summary>
    public static async IAsyncEnumerable<ImportedRow> ReadXlsxAsync(
        Stream input, ImportReadLimits? limits = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var budget = new Budget(input, limits, cancellationToken);
        if (!input.CanSeek || input.Position != 0)
            throw new ArgumentException("XLSX requires a seekable stream at position zero.", nameof(input));
        if (input.Length > budget.Limits.MaxInputBytes)
            throw new InvalidDataException("Import byte limit exceeded.");
        using var bounded = new ImportInputStream(input, budget.Limits.MaxInputBytes, true, cancellationToken);
        XlsxPackageGuard.Validate(bounded, budget.Limits, cancellationToken);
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
                budget.StartRow(count);
                if (reader.RowNumber > budget.Limits.MaxRows)
                    throw new InvalidDataException("Import row limit exceeded.");
                var cells = new object?[count];
                for (var index = 0; index < count; index++)
                {
                    var value = reader.GetExcelValue(index);
                    cells[index] = value switch
                    {
                        DBNull => null,
                        ExcelErrorCode => throw new InvalidDataException("XLSX contains an error cell."),
                        double when reader.GetFormat(index)?.Kind == FormatKind.Date => reader.GetDateTime(index),
                        double when reader.GetFormat(index)?.Kind == FormatKind.Time => reader.GetFieldValue<TimeSpan>(index),
                        _ => value,
                    };
                }
                budget.ValidateValues(cells);
                yield return new ImportedRow(reader.WorksheetName, reader.RowNumber, Array.AsReadOnly(cells));
            }
            cancellationToken.ThrowIfCancellationRequested();
        } while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));
        cancellationToken.ThrowIfCancellationRequested();
    }

    private sealed class Budget
    {
        private readonly CancellationToken _token;
        private long _rows, _cells;
        internal ImportReadLimits Limits { get; }

        internal Budget(Stream input, ImportReadLimits? limits, CancellationToken token)
        {
            ArgumentNullException.ThrowIfNull(input);
            if (!input.CanRead) throw new ArgumentException("Import stream must be readable.", nameof(input));
            Limits = limits ?? new ImportReadLimits();
            Limits.Validate();
            _token = token;
            token.ThrowIfCancellationRequested();
        }

        internal void StartRow(int count)
        {
            _token.ThrowIfCancellationRequested();
            if (++_rows > Limits.MaxRows || count > Limits.MaxColumns || count > Limits.MaxCells - _cells)
                throw new InvalidDataException("Import row, column or cell limit exceeded.");
            _cells += count;
        }

        internal void ValidateValues(object?[] cells)
        {
            long length = 0;
            foreach (var cell in cells)
            {
                if (cell is not string value) continue;
                length += value.Length;
                if (value.Length > Limits.MaxCellChars || length > Limits.MaxRecordChars || value.Contains('\0'))
                    throw new InvalidDataException("Import text limit exceeded or NUL encountered.");
            }
        }
    }
}
