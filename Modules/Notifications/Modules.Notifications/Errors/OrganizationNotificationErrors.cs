using ResulTus;

namespace Modules.Notifications.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class OrganizationNotificationErrors
{
    [ErrorFactory("ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation, "A positive organization identifier is required.")]
    public static partial Error ScopeRequired();
    [ErrorFactory("ORGANIZATION_NOT_FOUND", ErrorType.NotFound, "The organization is not available.")]
    public static partial Error OrganizationNotAvailable();
    [ErrorFactory("ORGANIZATION_FORBIDDEN", ErrorType.Forbidden, "The requested organization permission is required.")]
    public static partial Error Forbidden();
    [ErrorFactory("NOTIFICATION_NOT_FOUND", ErrorType.NotFound, "The notification is not available.")]
    public static partial Error NotFound();
    [ErrorFactory("NOTIFICATION_INVALID", ErrorType.Validation, "The notification request is invalid.")]
    public static partial Error Invalid();
    [ErrorFactory("LAB_OUTBOX_LEASE_LOST", ErrorType.Conflict, "The outbox lease is no longer owned by this worker.")]
    public static partial Error LeaseLost();
    [ErrorFactory("NOTIFICATION_SOURCE_INVALID", ErrorType.Unexpected, "The persisted notification source is inconsistent.")]
    public static partial Error SourceInvalid();
    [ErrorFactory("NOTIFICATION_WAKE_FAILED", ErrorType.Unexpected, "The committed notification wake could not be sent.")]
    public static partial Error WakeFailed();
}
