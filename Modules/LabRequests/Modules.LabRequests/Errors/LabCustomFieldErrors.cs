using ResulTus;

namespace Modules.LabRequests.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class LabCustomFieldErrors
{
    [ErrorFactory("LAB_CUSTOM_FIELD_SCHEMA_CONFLICT", ErrorType.Conflict, "The custom field schema changed or the operation would invalidate existing requests.")]
    public static partial Error SchemaConflict();

    [ErrorFactory("LAB_CUSTOM_FIELD_INVALID", ErrorType.Validation, "The custom field definition or value is invalid.")]
    public static partial Error Invalid();

    [ErrorFactory("LAB_CUSTOM_FIELD_NOT_FOUND", ErrorType.NotFound, "The custom field is not available.")]
    public static partial Error NotFound();

    [ErrorFactory("LAB_CUSTOM_FIELD_SCHEMA_LIMIT", ErrorType.Conflict, "The custom field schema has reached its limit.")]
    public static partial Error SchemaLimit();
}
