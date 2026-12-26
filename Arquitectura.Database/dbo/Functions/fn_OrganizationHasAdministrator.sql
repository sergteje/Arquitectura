-- Both administration permissions must belong to at least one active user.
CREATE FUNCTION dbo.fn_OrganizationHasAdministrator(@OrganizationId BIGINT)
RETURNS BIT
AS BEGIN
    RETURN CAST(CASE WHEN EXISTS (
        SELECT m.UserId
        FROM dbo.OrganizationMemberships m
        CROSS APPLY dbo.fn_OrganizationPermissions(m.OrganizationId, m.UserId) p
        WHERE m.OrganizationId=@OrganizationId
        AND p.PermissionCode IN ('organizations.roles.manage', 'organizations.members.manage')
        GROUP BY m.UserId
        HAVING COUNT(*)=2
    ) THEN 1 ELSE 0 END AS BIT);
END;
