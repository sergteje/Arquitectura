using ResulTus;

namespace BuildingBlocks.Abstractions.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class PdfReportErrors
{
    [ErrorFactory("PDF_REPORT_INVALID", ErrorType.Validation, "The PDF report or its text is invalid.")]
    public static partial Error InvalidReport();

    [ErrorFactory("PDF_REPORT_LIMIT_EXCEEDED", ErrorType.Validation, "The PDF report exceeds its allowed size or row limit.")]
    public static partial Error LimitExceeded();

    [ErrorFactory("PDF_REPORT_VALUE_INVALID", ErrorType.Validation, "A PDF report value is out of range or has more than two decimal places.")]
    public static partial Error InvalidValue();

    [ErrorFactory("PDF_DESTINATION_INVALID", ErrorType.Validation, "A writable PDF destination is required.")]
    public static partial Error InvalidDestination();

    [ErrorFactory("PDF_WRITE_FAILED", ErrorType.Unexpected, "The PDF could not be written.")]
    public static partial Error WriteFailed();
}
