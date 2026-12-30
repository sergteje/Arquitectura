using ResulTus;

namespace Modules.Organizations.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class OrganizationJobErrors
{
    [ErrorFactory("ORGANIZATION_JOBS_INVALID", ErrorType.Validation, "The job identifier or page is invalid.")]
    public static partial Error Invalid();
    [ErrorFactory("ORGANIZATION_JOB_NOT_AVAILABLE", ErrorType.NotFound, "The organization job is not available.")]
    public static partial Error NotAvailable();
    [ErrorFactory("ORGANIZATION_JOB_CONFLICT", ErrorType.Conflict, "The organization job is already terminal.")]
    public static partial Error Conflict();
}
