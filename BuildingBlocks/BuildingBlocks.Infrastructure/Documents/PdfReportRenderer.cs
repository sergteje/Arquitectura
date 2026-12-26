using System.Globalization;
using BuildingBlocks.Abstractions.Errors;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Documents;

/// <summary>Renders bounded, neutral laboratory reports without owning the destination stream.</summary>
public static class PdfReportRenderer
{
    public const int MaxRows = 500;
    public const int MaxDescriptionLength = 250;
    public const decimal MaxAbsoluteValue = 999_999_999.99m;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>
    /// Writes a PDF at the destination's current position. The caller configures the QuestPDF
    /// license at startup and must discard any partial output on a failure Result or cancellation. Validation and
    /// expected destination IO failures are typed Results; unexpected rendering faults propagate.
    /// Cancellation is cooperative; the native rendering phase cannot be forcibly interrupted.
    /// </summary>
    public static Result Render(PdfReport? report, Stream? destination, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (destination is null || !destination.CanWrite)
            return Result.Failure(PdfReportErrors.InvalidDestination());

        return Snapshot(report, cancellationToken).Match(
            snapshot => Write(snapshot, destination, cancellationToken),
            Result.Failure);
    }

    private static Result<ReportSnapshot> Snapshot(PdfReport? report, CancellationToken cancellationToken)
    {
        if (report is null || report.Rows is null)
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());

        var title = ValidateText(report.Title, 100);
        if (title.TryGetError(out var titleError))
            return Result<ReportSnapshot>.Failure(titleError);
        var reference = ValidateText(report.Reference, 80);
        if (reference.TryGetError(out var referenceError))
            return Result<ReportSnapshot>.Failure(referenceError);

        var declaredCount = report.Rows.Count;
        if (declaredCount < 0)
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
        if (declaredCount > MaxRows)
            return Result<ReportSnapshot>.Failure(PdfReportErrors.LimitExceeded());

        // Bound both the advertised count and the actual enumeration. The table and total
        // use the same snapshot; inconsistent counts are normal validation failures.
        var rows = new List<PdfReportRow>(declaredCount);
        decimal total = 0;
        IEnumerator<PdfReportRow> enumerator;
        try
        {
            enumerator = report.Rows.GetEnumerator();
        }
        catch (InvalidOperationException)
        {
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
        }

        using (enumerator)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PdfReportRow? row;
                try
                {
                    if (!enumerator.MoveNext())
                        break;
                    row = enumerator.Current;
                }
                catch (InvalidOperationException)
                {
                    // A supplied mutable collection can invalidate its enumerator. Only
                    // the collection boundary is caught; computation faults remain exceptional.
                    return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
                }

                if (rows.Count == MaxRows)
                    return Result<ReportSnapshot>.Failure(PdfReportErrors.LimitExceeded());
                if (row is null)
                    return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
                var description = ValidateText(row.Description, MaxDescriptionLength);
                if (description.TryGetError(out var descriptionError))
                    return Result<ReportSnapshot>.Failure(descriptionError);
                if (row.Value < -MaxAbsoluteValue || row.Value > MaxAbsoluteValue ||
                    decimal.Round(row.Value, 2) != row.Value)
                    return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidValue());
                rows.Add(row);
                total += row.Value;
            }
        }

        if (rows.Count != declaredCount)
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
        return Result<ReportSnapshot>.Success(new(report.Title, report.Reference, report.Date, rows, total));
    }

    private static Result Write(ReportSnapshot report, Stream destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = report.Rows;
        var total = report.Total;
        try
        {
            Document.Create(document =>
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(32);
                    page.DefaultTextStyle(style => style.FontFamily("Lato").FontSize(10));
                    page.Header().PaddingBottom(12).Column(header =>
                    {
                        header.Item().Text(report.Title).FontSize(18).SemiBold();
                        header.Item().Text($"Referencia: {report.Reference}");
                        header.Item().Text($"Fecha: {report.Date.ToString("dd/MM/yyyy", Spanish)}");
                    });
                    page.Content().Column(content =>
                    {
                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(28);
                                columns.RelativeColumn();
                                columns.ConstantColumn(100);
                            });
                            table.Header(header =>
                            {
                                header.Cell().Element(HeaderCell).Text("N.º");
                                header.Cell().Element(HeaderCell).Text("Descripción");
                                header.Cell().Element(HeaderCell).AlignRight().Text("Valor");
                            });

                            for (var index = 0; index < rows.Count; index++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var row = rows[index];
                                table.Cell().Element(BodyCell).Text((index + 1).ToString(Spanish));
                                table.Cell().Element(BodyCell).Text(row.Description);
                                table.Cell().Element(BodyCell).AlignRight().Text(row.Value.ToString("N2", Spanish));
                            }
                        });

                        if (rows.Count == 0)
                            content.Item().PaddingVertical(8).Text("Sin registros.");
                        content.Item().PaddingTop(10).AlignRight().Text($"Total: {total.ToString("N2", Spanish)}").SemiBold();
                    });
                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.Span("Página ");
                        text.CurrentPageNumber();
                        text.Span(" de ");
                        text.TotalPages();
                    });
                });
            }).WithMetadata(new DocumentMetadata { Title = report.Title }).GeneratePdf(destination);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ObjectDisposedException or NotSupportedException)
        {
            // Expected failures from the destination/third-party IO boundary. No exception
            // message or partial output is exposed as a successful document.
            return Result.Failure(PdfReportErrors.WriteFailed());
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Result.Success();
    }

    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Lighten3).Padding(5).DefaultTextStyle(style => style.SemiBold());

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5);

    private static Result ValidateText(string? value, int limit)
    {
        if (value is null)
            return Result.Failure(PdfReportErrors.InvalidReport());
        if (value.Length > limit)
            return Result.Failure(PdfReportErrors.LimitExceeded());
        if (string.IsNullOrWhiteSpace(value))
            return Result.Failure(PdfReportErrors.InvalidReport());

        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsControl(character) || char.IsLowSurrogate(character))
                return Result.Failure(PdfReportErrors.InvalidReport());
            if (char.IsHighSurrogate(character))
            {
                if (++index == value.Length || !char.IsLowSurrogate(value[index]))
                    return Result.Failure(PdfReportErrors.InvalidReport());
            }
        }
        return Result.Success();
    }

    private sealed record ReportSnapshot(string Title, string Reference, DateOnly Date,
        IReadOnlyList<PdfReportRow> Rows, decimal Total);
}
