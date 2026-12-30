using ResulTus;

namespace BuildingBlocks.Abstractions.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class DocumentFileErrors
{
    [ErrorFactory("DOCUMENT_INVALID", ErrorType.Validation, "The document filename, media type, content or size is invalid.")]
    public static partial Error Invalid();

    [ErrorFactory("DOCUMENT_NOT_AVAILABLE", ErrorType.NotFound, "The document is not available.")]
    public static partial Error NotAvailable();

    [ErrorFactory("DOCUMENT_STORAGE_CONFLICT", ErrorType.Conflict, "The document storage identifier is already in use.")]
    public static partial Error Conflict();

    [ErrorFactory("DOCUMENT_STORAGE_FAILED", ErrorType.Unexpected, "The document storage operation failed.")]
    public static partial Error StorageFailed();
}
