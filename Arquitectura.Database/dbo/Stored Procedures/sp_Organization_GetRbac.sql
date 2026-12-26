CREATE PROCEDURE dbo.sp_Organization_GetRbac
    @OrganizationId BIGINT, @ActorUserId INT, @ReadKind VARCHAR(16)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT;
        -- Single organization row serializes all RBAC readers and mutations.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        )
            SET @Status=1;

        IF @Status=0
        BEGIN
            IF @ReadKind='permissions'
                SET @Payload=(SELECT PermissionCode AS code FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                    ORDER BY PermissionCode FOR JSON PATH);
            ELSE IF @ReadKind='roles'
            BEGIN
                -- Member administrators need to select roles, not change their definitions.
                IF NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                    WHERE PermissionCode IN ('organizations.roles.manage','organizations.members.manage'))
                    SET @Status=2;
                ELSE
                    SET @Payload=(SELECT CONVERT(VARCHAR(20),r.RoleId) AS roleId, r.Name AS name,
                        JSON_QUERY(COALESCE((SELECT rp.PermissionCode AS code FROM dbo.OrganizationRolePermissions rp
                            WHERE rp.OrganizationId=r.OrganizationId AND rp.RoleId=r.RoleId ORDER BY rp.PermissionCode FOR JSON PATH),N'[]')) AS permissions
                        FROM dbo.OrganizationRoles r WHERE r.OrganizationId=@OrganizationId ORDER BY r.RoleId FOR JSON PATH);
            END
            ELSE IF @ReadKind='members'
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                    WHERE PermissionCode='organizations.members.manage')
                    SET @Status=2;
                ELSE
                    SET @Payload=(SELECT m.UserId AS userId, m.IsActive AS isActive,
                        JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),mr.RoleId) AS roleId FROM dbo.OrganizationMembershipRoles mr
                            WHERE mr.OrganizationId=m.OrganizationId AND mr.UserId=m.UserId ORDER BY mr.RoleId FOR JSON PATH),N'[]')) AS roles
                        FROM dbo.OrganizationMemberships m WHERE m.OrganizationId=@OrganizationId ORDER BY m.UserId FOR JSON PATH);
            END
            ELSE SET @Status=4;
        END;
        IF @Status=0 AND @Payload IS NULL SET @Payload=N'[]';

        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status, @Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
