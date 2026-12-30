using ResulTus;

namespace Modules.LabRequests.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class LabRequestOutboxErrors
{
    [ErrorFactory("LAB_OUTBOX_INVALID", ErrorType.Validation, "The outbox claim parameters are invalid.")]
    public static partial Error InvalidClaim();
    [ErrorFactory("LAB_OUTBOX_LEASE_LOST", ErrorType.Conflict, "The outbox lease is no longer owned by this worker.")]
    public static partial Error LeaseLost();
    [ErrorFactory("LAB_OUTBOX_CONSUMER_CONFIGURATION", ErrorType.Unexpected, "Required outbox receivers are not configured.")]
    public static partial Error ConsumerConfiguration();
    [ErrorFactory("LAB_OUTBOX_CONSUMER_FAILED", ErrorType.Unexpected, "An outbox receiver failed.")]
    public static partial Error ConsumerFailed();
}
