using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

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
    /// license at startup and must discard any partial output if rendering fails or is cancelled.
    /// Cancellation is cooperative; the native rendering phase cannot be forcibly interrupted.
    /// </summary>
    public static void Render(PdfReport report, Stream destination, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination must be writable.", nameof(destination));

        ValidateText(report.Title, 100, nameof(report.Title));
        ValidateText(report.Reference, 80, nameof(report.Reference));
        ArgumentNullException.ThrowIfNull(report.Rows);
        if (report.Rows.Count > MaxRows)
            throw new ArgumentException("Too many report rows.", nameof(report));

        // Take a bounded snapshot so the table and total use exactly the same data.
        var rows = new List<PdfReportRow>(report.Rows.Count);
        decimal total = 0;
        foreach (var row in report.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(row);
            if (rows.Count == MaxRows)
                throw new ArgumentException("Too many report rows.", nameof(report));
            ValidateText(row.Description, MaxDescriptionLength, nameof(row.Description));
            if (row.Value < -MaxAbsoluteValue || row.Value > MaxAbsoluteValue ||
                decimal.Round(row.Value, 2) != row.Value)
                throw new ArgumentException("Values must be in range with at most two decimal places.", nameof(report));
            rows.Add(row);
            total += row.Value;
        }

        cancellationToken.ThrowIfCancellationRequested();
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
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Lighten3).Padding(5).DefaultTextStyle(style => style.SemiBold());

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5);

    private static void ValidateText(string value, int limit, string parameter)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new ArgumentException("Text must be nonempty, bounded and free of control characters.", parameter);
    }
}
