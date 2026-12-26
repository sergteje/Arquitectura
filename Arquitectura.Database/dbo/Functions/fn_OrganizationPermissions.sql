-- All permissions are effective only while every membership boundary is active.
CREATE FUNCTION dbo.fn_OrganizationPermissions(@OrganizationId BIGINT, @UserId INT)
RETURNS TABLE
AS RETURN (
    SELECT DISTINCT rp.PermissionCode
    FROM dbo.OrganizationMemberships m
    JOIN dbo.Organizations o ON o.Id=m.OrganizationId AND o.IsActive=1
    JOIN dbo.Users u ON u.Id=m.UserId AND u.IsActive=1
    JOIN dbo.OrganizationMembershipRoles mr ON mr.OrganizationId=m.OrganizationId AND mr.UserId=m.UserId
    JOIN dbo.OrganizationRolePermissions rp ON rp.OrganizationId=mr.OrganizationId AND rp.RoleId=mr.RoleId
    WHERE m.OrganizationId=@OrganizationId AND m.UserId=@UserId AND m.IsActive=1
);
