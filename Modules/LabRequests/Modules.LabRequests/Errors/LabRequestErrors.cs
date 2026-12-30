using ResulTus;

namespace Modules.LabRequests.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class LabRequestErrors
{
    [ErrorFactory("ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation, "A positive organization identifier is required.")]
    public static partial Error ScopeRequired();
    [ErrorFactory("ORGANIZATION_NOT_FOUND", ErrorType.NotFound, "The organization is not available.")]
    public static partial Error OrganizationNotAvailable();
    [ErrorFactory("ORGANIZATION_FORBIDDEN", ErrorType.Forbidden, "The requested organization permission is required.")]
    public static partial Error Forbidden();
    [ErrorFactory("LAB_REQUEST_NOT_FOUND", ErrorType.NotFound, "The laboratory request is not available.")]
    public static partial Error NotFound();
    [ErrorFactory("LAB_REQUEST_INVALID", ErrorType.Validation, "The laboratory request content or identifier is invalid.")]
    public static partial Error Invalid();
    [ErrorFactory("LAB_REQUEST_SEPARATION_REQUIRED", ErrorType.Forbidden, "The requester or submitting actor cannot approve or reject their own request.")]
    public static partial Error SeparationRequired();
    [ErrorFactory("LAB_REQUEST_IDEMPOTENCY_CONFLICT", ErrorType.Conflict, "This idempotency key was already used with different request data.")]
    public static partial Error IdempotencyConflict();
    [ErrorFactory("LAB_REQUEST_CONFLICT", ErrorType.Conflict, "The laboratory request changed or is no longer editable. Reload it before retrying.")]
    public static partial Error Conflict();
    [ErrorFactory("LAB_REQUEST_SERIES_UNAVAILABLE", ErrorType.Conflict, "Configure an available series for this fiscal year before submitting.")]
    public static partial Error SeriesUnavailable();
}
