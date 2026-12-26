using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Infrastructure.Importing;
using Modules.LabRequests.Features;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Contracts;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Infrastructure.Importing;

/// <summary>Reads the authorized private source and maps the neutral import template without writing anything.</summary>
public sealed class LabRequestImportReader(IAuthorizedDocumentReader? documents = null) : ILabRequestImportReader
{
    internal const int MaximumDataRows = 500;
    private const long MaximumDocumentBytes = 10 * 1024 * 1024;
    private const string CsvContentType = "text/csv";
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly string[] Headers = ["Subject", "Notes", "Line"];

    // Slightly wider than the three-column template so ordinary ragged/extra-column rows get row feedback.
    // Large input/record/row/column violations still fail the complete file at its technical boundary.
    private static readonly ImportReadLimits Limits = new()
    {
        MaxInputBytes = MaximumDocumentBytes,
        MaxRows = MaximumDataRows + 1,
        MaxColumns = 16,
        MaxCells = (MaximumDataRows + 1) * 16,
        MaxCellChars = 4_096,
        MaxRecordChars = 65_536,
    };

    public async Task<Result<LabRequestImportSnapshot>> ReadAsync(long organizationId, Guid documentId, CancellationToken token)
    {
        if (documents is null)
            return Result<LabRequestImportSnapshot>.Failure(LabRequestImportErrors.NotAvailable());
        var opened = await documents.OpenAsync(organizationId, documentId, token);
        return await opened.Ensure(source => source is not null, () => LabRequestImportErrors.InvalidSnapshot())
            .Match(source => ReadSourceAsync(source, token), error => Task.FromResult(Result<LabRequestImportSnapshot>.Failure(error)));
    }

    private static async Task<Result<LabRequestImportSnapshot>> ReadSourceAsync(AuthorizedDocumentContent source, CancellationToken token)
    {
        await using var stream = source.Content;
        // The authorized document boundary verifies SHA over the actual immutable file before opening it.
        return await Result.Success()
            .Ensure(() => source.ContentType is CsvContentType or XlsxContentType, () => LabRequestImportErrors.UnsupportedFile())
            .Ensure(() => source.SizeBytes is > 0 and <= MaximumDocumentBytes && source.Sha256Hex is { Length: 64 }
                && source.Sha256Hex.All(Uri.IsHexDigit), () => LabRequestImportErrors.InvalidSnapshot())
            .Match(() => ReadRowsAsync(source, stream, token), error => Task.FromResult(Result<LabRequestImportSnapshot>.Failure(error)));
    }

    private static async Task<Result<LabRequestImportSnapshot>> ReadRowsAsync(AuthorizedDocumentContent source, Stream stream, CancellationToken token)
    {
        var imported = source.ContentType == CsvContentType
            ? ImportFileReader.ReadCsvAsync(stream, Limits, cancellationToken: token)
            : ImportFileReader.ReadXlsxAsync(stream, Limits, token);
        var rows = new List<LabRequestImportRow>();
        var sawHeader = false;
        string? worksheet = null;

        await foreach (var item in imported.WithCancellation(token))
        {
            // Any terminal file-level failure invalidates the entire preview, including rows already emitted.
            if (!item.TryGetValue(out var row, out var error) || row is null)
                return Result<LabRequestImportSnapshot>.Failure(item.IsFailure ? error : LabRequestImportErrors.InvalidSnapshot());
            if (!sawHeader)
            {
                if (row.RowNumber != 1 || !IsHeader(row.Cells) ||
                    (source.ContentType == XlsxContentType && row.Worksheet is not { Length: >= 1 and <= 31 }))
                    return Result<LabRequestImportSnapshot>.Failure(LabRequestImportErrors.InvalidTemplate());
                sawHeader = true;
                worksheet = row.Worksheet;
                continue;
            }

            // Do not silently skip a second sheet (even if it happens to contain another header).
            if (!string.Equals(worksheet, row.Worksheet, StringComparison.Ordinal))
                return Result<LabRequestImportSnapshot>.Failure(LabRequestImportErrors.InvalidTemplate());
            rows.Add(Map(row));
        }

        token.ThrowIfCancellationRequested();
        if (!sawHeader || rows.Count == 0)
            return Result<LabRequestImportSnapshot>.Failure(LabRequestImportErrors.Empty());

        return Result<LabRequestImportSnapshot>.Success(new(source.Sha256Hex, rows.AsReadOnly()));
    }

    private static bool IsHeader(IReadOnlyList<object?> cells) =>
        cells.Count == Headers.Length &&
        Headers.Select((header, index) => string.Equals(cells[index] as string, header, StringComparison.OrdinalIgnoreCase)).All(match => match);

    private static LabRequestImportRow Map(ImportedRow row)
    {
        var issues = new List<LabRequestImportIssue>();
        if (row.Cells.Count != Headers.Length)
        {
            issues.Add(new("IMPORT_COLUMN_COUNT", "row", "error"));
            return new(row.RowNumber, row.Worksheet, null, null, null, issues.AsReadOnly());
        }

        var subject = ReadText(row.Cells[0], "subject", LabRequestRules.MaximumTextLength, true, issues);
        var notes = ReadText(row.Cells[1], "notes", LabRequestRules.MaximumNotesLength, false, issues);
        var line = ReadText(row.Cells[2], "line", LabRequestRules.MaximumTextLength, true, issues);
        return new(row.RowNumber, row.Worksheet, subject, notes, line, issues.AsReadOnly());
    }

    private static string? ReadText(object? cell, string field, int maximumLength, bool required,
        List<LabRequestImportIssue> issues)
    {
        if (cell is not null and not string)
        {
            issues.Add(new("IMPORT_TEXT_TYPE", field, "error"));
            return null;
        }
        var original = cell as string;
        if (string.IsNullOrWhiteSpace(original))
        {
            if (required) issues.Add(new("IMPORT_TEXT_REQUIRED", field, "error"));
            else if (!string.IsNullOrEmpty(original)) issues.Add(new("IMPORT_WHITESPACE_NORMALIZED", field, "warning"));
            return null;
        }

        // Required fields follow the neutral request rules; surrounding whitespace is normalized explicitly.
        // Notes retain internal and surrounding whitespace when not blank.
        var value = required ? original.Trim() : original;
        if (value.Length > maximumLength)
        {
            issues.Add(new("IMPORT_TEXT_LENGTH", field, "error"));
            // Do not amplify invalid, oversized text in the API preview.
            return null;
        }
        if (value != original) issues.Add(new("IMPORT_WHITESPACE_NORMALIZED", field, "warning"));
        var trimmedStart = value.TrimStart();
        if (trimmedStart.Length > 0 && trimmedStart[0] is '=' or '+' or '-' or '@')
            issues.Add(new("IMPORT_FORMULA_LIKE_LITERAL", field, "warning"));

        return value;
    }
}
