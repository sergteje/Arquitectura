-- Effective row and column capability class. Broad read takes precedence over own read;
-- Notes alone cannot grant row access. All consumers still enforce active scope under the org lock.
CREATE FUNCTION dbo.fn_LabRequestReadMask(@OrganizationId BIGINT,@ActorUserId INT)
RETURNS TABLE
AS RETURN (
    SELECT CONVERT(TINYINT,
        CASE WHEN p.ReadAll=1 THEN 2 WHEN p.ReadOwn=1 THEN 1 ELSE 0 END
        + CASE WHEN (p.ReadAll=1 OR p.ReadOwn=1) AND p.Notes=1 THEN 4 ELSE 0 END) AS AccessMask
    FROM (
        SELECT MAX(CASE WHEN PermissionCode='requests.read' THEN 1 ELSE 0 END) AS ReadAll,
            MAX(CASE WHEN PermissionCode='requests.read.own' THEN 1 ELSE 0 END) AS ReadOwn,
            MAX(CASE WHEN PermissionCode='requests.notes.read' THEN 1 ELSE 0 END) AS Notes
        FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
    ) p
);
