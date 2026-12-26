CREATE PROCEDURE dbo.sp_Organization_SetRole
    @OrganizationId BIGINT, @ActorUserId INT, @RoleId BIGINT=NULL, @Name NVARCHAR(100),
    @PermissionCodes NVARCHAR(MAX)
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

        DECLARE @ActorPermissions TABLE (Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @ActorPermissions SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId);
            IF NOT EXISTS(SELECT 1 FROM @ActorPermissions WHERE Code='organizations.roles.manage') SET @Status=2;
        END;
        IF @Status=0 AND (@Name IS NULL OR LEN(LTRIM(RTRIM(@Name)))=0 OR @PermissionCodes IS NULL OR ISJSON(@PermissionCodes, ARRAY)<>1)
            SET @Status=4;
        IF @Status=0 AND EXISTS (SELECT 1 FROM OPENJSON(@PermissionCodes)
            WHERE [type]<>1 OR [value] COLLATE Latin1_General_100_BIN2 NOT IN ('organizations.roles.manage', 'organizations.members.manage', 'requests.read', 'requests.read.own', 'requests.audit.read', 'requests.notes.read', 'requests.customFields.manage', 'requests.write', 'requests.approve', 'requests.execute', 'documents.read', 'documents.write', 'documents.delete', 'jobs.read', 'jobs.manage', 'notifications.read.own')
            OR DATALENGTH([value])<>2*LEN([value]))
            SET @Status=4;
        IF @Status=0 AND (SELECT COUNT(*) FROM OPENJSON(@PermissionCodes))>15 SET @Status=4;
        IF @Status=0 AND @RoleId IS NOT NULL AND NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationRoles WHERE OrganizationId=@OrganizationId AND RoleId=@RoleId)
            SET @Status=3;
        -- Cannot create or alter any role with rights outside the actor's current grant.
        IF @Status=0 AND (
            EXISTS(SELECT [value] COLLATE Latin1_General_100_BIN2 FROM OPENJSON(@PermissionCodes) EXCEPT SELECT Code FROM @ActorPermissions)
            OR EXISTS(SELECT PermissionCode FROM dbo.OrganizationRolePermissions WHERE OrganizationId=@OrganizationId AND RoleId=@RoleId
                EXCEPT SELECT Code FROM @ActorPermissions))
            SET @Status=2;
        IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.OrganizationRoles
            WHERE OrganizationId=@OrganizationId AND Name=@Name AND (@RoleId IS NULL OR RoleId<>@RoleId))
            SET @Status=6;
        IF @Status=0
        BEGIN
            DECLARE @Action VARCHAR(32)='role.update';
            IF @RoleId IS NULL
            BEGIN
                INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(@OrganizationId,@Name);
                SET @RoleId=CONVERT(BIGINT,SCOPE_IDENTITY());
                SET @Action='role.create';
            END
            ELSE UPDATE dbo.OrganizationRoles SET Name=@Name WHERE OrganizationId=@OrganizationId AND RoleId=@RoleId;
            DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@OrganizationId AND RoleId=@RoleId;
            INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
            SELECT DISTINCT @OrganizationId,@RoleId,CONVERT(VARCHAR(64),[value]) FROM OPENJSON(@PermissionCodes);
            IF dbo.fn_OrganizationHasAdministrator(@OrganizationId)=0 SET @Status=5;
            ELSE
            BEGIN
                INSERT dbo.OrganizationRbacAudit(OrganizationId,ActorUserId,ActionCode,TargetId)
                    VALUES(@OrganizationId,@ActorUserId,@Action,@RoleId);
                SET @Payload=(SELECT CONVERT(VARCHAR(20),@RoleId) AS roleId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
            END;
        END;

        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status, @Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
