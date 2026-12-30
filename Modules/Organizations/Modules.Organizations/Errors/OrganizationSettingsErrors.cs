using ResulTus;

namespace Modules.Organizations.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class OrganizationSettingsErrors
{
    [ErrorFactory("ORGANIZATION_SETTINGS_INVALID", ErrorType.Validation, "The settings, scope or version is invalid.")]
    public static partial Error Invalid();
    [ErrorFactory("ORGANIZATION_SETTINGS_BRANCH_UNAVAILABLE", ErrorType.NotFound, "The branch is not available.")]
    public static partial Error BranchUnavailable();
    [ErrorFactory("ORGANIZATION_SETTINGS_CONFLICT", ErrorType.Conflict, "The settings version has changed.")]
    public static partial Error Conflict();
}
