using ResulTus;

namespace Modules.DataTable.Scoped;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class LabRequestGridErrors
{
    [ErrorFactory("ORGANIZATION_NOT_FOUND", ErrorType.NotFound, "The organization is not available.")]
    public static partial Error OrganizationNotAvailable();

    [ErrorFactory("ORGANIZATION_FORBIDDEN", ErrorType.Forbidden, "The requested organization permission is required.")]
    public static partial Error Forbidden();

    [ErrorFactory("GRID_PRIVATE_PROJECTION_INVALID", ErrorType.Unexpected, "The scoped grid returned an invalid projection.")]
    public static partial Error InvalidProjection();
}
