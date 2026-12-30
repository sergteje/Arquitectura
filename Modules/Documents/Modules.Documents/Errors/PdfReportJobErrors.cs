using ResulTus;

namespace Modules.Documents.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class PdfReportJobErrors
{
    [ErrorFactory("PDF_JOB_INVALID", ErrorType.Validation, "The report request or locale is invalid.")]
    public static partial Error Invalid();

    [ErrorFactory("PDF_JOB_NOT_AVAILABLE", ErrorType.NotFound, "The report job is not available.")]
    public static partial Error NotAvailable();

    [ErrorFactory("PDF_JOB_QUOTA", ErrorType.Conflict, "The report job quota has been reached.")]
    public static partial Error Quota();

    [ErrorFactory("PDF_JOB_CONFLICT", ErrorType.Conflict, "The report job is already terminal.")]
    public static partial Error Conflict();

    [ErrorFactory("PDF_SOURCE_CHANGED", ErrorType.Conflict, "The source request changed before the report completed.")]
    public static partial Error SourceChanged();

    [ErrorFactory("PDF_JOB_TIMEOUT", ErrorType.Timeout, "The report generation deadline expired.")]
    public static partial Error Timeout();

    [ErrorFactory("PDF_JOB_FAILED", ErrorType.Unexpected, "The report job could not be completed.")]
    public static partial Error Failed();

    [ErrorFactory("PDF_JOB_DISPATCH_FAILED", ErrorType.Unexpected, "The report job could not be dispatched.")]
    public static partial Error DispatchFailed();
}
