using ResulTus;

namespace Modules.Organizations.Errors;

[ResultErrors]
public static partial class OrganizationErrors
{
    [ErrorFactory("ORGANIZATION_SCOPE_REQUIRED", ErrorType.Validation, "A positive organization identifier is required.")]
    public static partial Error ScopeRequired();

    [ErrorFactory("ORGANIZATION_NOT_FOUND", ErrorType.NotFound, "The organization is not available.")]
    public static partial Error NotAvailable();
    [ErrorFactory("ORGANIZATION_FORBIDDEN", ErrorType.Forbidden, "The organization permission is required.")]
    public static partial Error Forbidden();

    [ErrorFactory("ORGANIZATION_RBAC_TARGET_NOT_FOUND", ErrorType.NotFound, "The organization role or member is not available.")]
    public static partial Error RbacTargetNotFound();

    [ErrorFactory("ORGANIZATION_RBAC_INVALID", ErrorType.Validation, "The organization membership or role request is invalid.")]
    public static partial Error InvalidRbacRequest();

    [ErrorFactory("ORGANIZATION_LAST_ADMIN", ErrorType.Conflict, "The organization must retain an active administrator.")]
    public static partial Error LastAdministrator();

    [ErrorFactory("ORGANIZATION_ROLE_NAME_CONFLICT", ErrorType.Conflict, "This role name already exists in the organization.")]
    public static partial Error RoleNameConflict();
    [ErrorFactory("ORGANIZATION_INVITATION_NOT_FOUND", ErrorType.NotFound, "The organization invitation is not available.")]
    public static partial Error InvitationNotAvailable();

    [ErrorFactory("ORGANIZATION_INVITATION_INVALID", ErrorType.Validation, "The organization invitation request is invalid.")]
    public static partial Error InvalidInvitation();

    [ErrorFactory("ORGANIZATION_MEMBER_ALREADY_EXISTS", ErrorType.Conflict, "The organization membership already exists.")]
    public static partial Error MembershipAlreadyExists();
}
