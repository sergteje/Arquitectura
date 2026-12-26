using ResulTus;

namespace Modules.Organizations.Errors;

[ResultErrors]
public static partial class OrganizationErrors
{
    [ErrorFactory("ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation, "A positive organization identifier is required.")]
    public static partial Error ScopeRequired();

    [ErrorFactory("ORGANIZATION_NOT_FOUND", ErrorType.NotFound, "The organization is not available.")]
    public static partial Error NotAvailable();
}
