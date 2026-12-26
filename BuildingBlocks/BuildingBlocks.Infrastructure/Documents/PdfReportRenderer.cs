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

    private static readonly Labels Spanish = new(CultureInfo.GetCultureInfo("es-ES"), "dd/MM/yyyy",
        "Referencia", "Fecha", "Asunto", "N.º", "Descripción", "Valor", "Total", "Total líneas", "Sin registros.", "Página ", " de ");
    private static readonly Labels English = new(CultureInfo.GetCultureInfo("en-US"), "MM/dd/yyyy",
        "Reference", "Date", "Subject", "No.", "Description", "Value", "Total", "Total lines", "No records.", "Page ", " of ");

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
        if (report is null || report.Rows is null ||
            report.Locale is not (PdfReportLocale.EsEs or PdfReportLocale.EnUs) ||
            report.Measure is not (PdfReportMeasure.Value or PdfReportMeasure.LineCount))
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());

        var title = ValidateText(report.Title, 100);
        if (title.TryGetError(out var titleError))
            return Result<ReportSnapshot>.Failure(titleError);
        var reference = ValidateText(report.Reference, 80);
        if (reference.TryGetError(out var referenceError))
            return Result<ReportSnapshot>.Failure(referenceError);

        if (report.Subject is not null)
        {
            var subject = ValidateText(report.Subject, 200);
            if (subject.TryGetError(out var subjectError))
                return Result<ReportSnapshot>.Failure(subjectError);
        }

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
                    decimal.Round(row.Value, 2) != row.Value ||
                    (report.Measure == PdfReportMeasure.LineCount && row.Value != 1m))
                    return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidValue());
                rows.Add(row);
                total += row.Value;
            }
        }

        if (rows.Count != declaredCount)
            return Result<ReportSnapshot>.Failure(PdfReportErrors.InvalidReport());
        return Result<ReportSnapshot>.Success(new(report.Title, report.Reference, report.Date, rows, total,
            report.Subject, report.Locale, report.Measure));
    }

    private static Result Write(ReportSnapshot report, Stream destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = report.Rows;
        var total = report.Total;
        var labels = report.Locale == PdfReportLocale.EsEs ? Spanish : English;
        var withValues = report.Measure == PdfReportMeasure.Value;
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
                        header.Item().Text($"{labels.Reference}: {report.Reference}");
                        header.Item().Text($"{labels.Date}: {report.Date.ToString(labels.DateFormat, labels.Culture)}");
                        if (report.Subject is not null)
                            header.Item().Text($"{labels.Subject}: {report.Subject}");
                    });
                    page.Content().Column(content =>
                    {
                        content.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(28);
                                columns.RelativeColumn();
                                if (withValues)
                                    columns.ConstantColumn(100);
                            });
                            table.Header(header =>
                            {
                                header.Cell().Element(HeaderCell).Text(labels.Index);
                                header.Cell().Element(HeaderCell).Text(labels.Description);
                                if (withValues)
                                    header.Cell().Element(HeaderCell).AlignRight().Text(labels.Value);
                            });

                            for (var index = 0; index < rows.Count; index++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var row = rows[index];
                                table.Cell().Element(BodyCell).Text((index + 1).ToString(labels.Culture));
                                table.Cell().Element(BodyCell).Text(row.Description);
                                if (withValues)
                                    table.Cell().Element(BodyCell).AlignRight().Text(row.Value.ToString("N2", labels.Culture));
                            }
                        });

                        if (rows.Count == 0)
                            content.Item().PaddingVertical(8).Text(labels.Empty);
                        var totalText = withValues
                            ? $"{labels.Total}: {total.ToString("N2", labels.Culture)}"
                            : $"{labels.TotalLines}: {rows.Count.ToString("N0", labels.Culture)}";
                        content.Item().PaddingTop(10).AlignRight().Text(totalText).SemiBold();
                    });
                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.Span(labels.Page);
                        text.CurrentPageNumber();
                        text.Span(labels.Of);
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
        IReadOnlyList<PdfReportRow> Rows, decimal Total, string? Subject, PdfReportLocale Locale, PdfReportMeasure Measure);

    private sealed record Labels(CultureInfo Culture, string DateFormat, string Reference, string Date, string Subject,
        string Index, string Description, string Value, string Total, string TotalLines, string Empty, string Page, string Of);
}
