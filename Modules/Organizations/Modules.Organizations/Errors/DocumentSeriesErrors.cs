using ResulTus;

namespace Modules.Organizations.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class DocumentSeriesErrors
{
    [ErrorFactory("DOCUMENT_SERIES_INVALID", ErrorType.Validation, "The series prefix, fiscal year or version is invalid.")]
    public static partial Error Invalid();
    [ErrorFactory("DOCUMENT_SERIES_YEAR_UNAVAILABLE", ErrorType.NotFound, "The fiscal year is not available.")]
    public static partial Error YearUnavailable();
    [ErrorFactory("DOCUMENT_SERIES_CONFLICT", ErrorType.Conflict, "The series has changed or already issued a document.")]
    public static partial Error Conflict();
}
