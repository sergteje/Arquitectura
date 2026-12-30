using ResulTus;

namespace Modules.LabRequests.Importing;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class LabRequestImportErrors
{
    [ErrorFactory("LAB_IMPORT_FILE_UNSUPPORTED", ErrorType.Validation, "The import requires a CSV or XLSX document.")]
    public static partial Error UnsupportedFile();

    [ErrorFactory("LAB_IMPORT_TEMPLATE_INVALID", ErrorType.Validation, "Use a single populated worksheet or CSV with Subject, Notes, Line headers in order.")]
    public static partial Error InvalidTemplate();

    [ErrorFactory("LAB_IMPORT_EMPTY", ErrorType.Validation, "The template contains no data rows.")]
    public static partial Error Empty();

    [ErrorFactory("LAB_IMPORT_NOT_AVAILABLE", ErrorType.NotFound, "The import preview or its source document is not available.")]
    public static partial Error NotAvailable();

    [ErrorFactory("LAB_IMPORT_NOT_COMMITTABLE", ErrorType.Conflict, "The preview contains errors and cannot be committed.")]
    public static partial Error NotCommittable();

    [ErrorFactory("LAB_IMPORT_SNAPSHOT_INVALID", ErrorType.Unexpected, "The server could not create or validate the import snapshot.")]
    public static partial Error InvalidSnapshot();
    [ErrorFactory("LAB_IMPORT_CUSTOM_FIELDS_REQUIRED", ErrorType.Conflict, "The active schema requires custom fields not supported by this import template.")]
    public static partial Error RequiredCustomFields();
    [ErrorFactory("LAB_IMPORT_DISABLED", ErrorType.Conflict, "Import is disabled for this organization.")]
    public static partial Error Disabled();
}
