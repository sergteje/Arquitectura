namespace BuildingBlocks.Infrastructure.Documents;

public sealed record PdfReport(
    string Title,
    string Reference,
    DateOnly Date,
    IReadOnlyList<PdfReportRow> Rows);

public sealed record PdfReportRow(string Description, decimal Value);
