namespace BuildingBlocks.Infrastructure.Documents;

public enum PdfReportLocale { EsEs, EnUs }
public enum PdfReportMeasure { Value, LineCount }

public sealed record PdfReport(
    string Title,
    string Reference,
    DateOnly Date,
    IReadOnlyList<PdfReportRow> Rows,
    string? Subject = null,
    PdfReportLocale Locale = PdfReportLocale.EsEs,
    PdfReportMeasure Measure = PdfReportMeasure.Value);

public sealed record PdfReportRow(string Description, decimal Value);
