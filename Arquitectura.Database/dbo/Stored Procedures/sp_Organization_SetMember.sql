CREATE PROCEDURE dbo.sp_Organization_SetMember
    @OrganizationId BIGINT, @ActorUserId INT, @TargetUserId INT, @IsActive BIT,
    @RoleIds NVARCHAR(MAX)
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
            IF NOT EXISTS(SELECT 1 FROM @ActorPermissions WHERE Code='organizations.members.manage') SET @Status=2;
        END;
        IF @Status=0 AND (@RoleIds IS NULL OR ISJSON(@RoleIds, ARRAY)<>1 OR @IsActive IS NULL OR @TargetUserId<=0) SET @Status=4;
        IF @Status=0 AND ((SELECT COUNT(*) FROM OPENJSON(@RoleIds))>32 OR EXISTS (
            SELECT 1 FROM OPENJSON(@RoleIds) WHERE [type]<>1 OR TRY_CONVERT(BIGINT,[value]) IS NULL
                OR TRY_CONVERT(BIGINT,[value])<=0 OR CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,[value]))<>[value]
                OR DATALENGTH([value])<>2*LEN([value])))
            SET @Status=4;
        DECLARE @RequestedRoles TABLE(Id BIGINT PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @RequestedRoles SELECT DISTINCT CONVERT(BIGINT,[value]) FROM OPENJSON(@RoleIds);
            -- Deactivation must remove every role; reactivation always requires explicit grants.
            IF @IsActive=0 AND EXISTS(SELECT 1 FROM @RequestedRoles) SET @Status=4;
            ELSE IF EXISTS(SELECT Id FROM @RequestedRoles EXCEPT
                SELECT RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=@OrganizationId)
                SET @Status=3;
        END;
        IF @Status=0 AND (
            EXISTS(SELECT rp.PermissionCode FROM dbo.OrganizationRolePermissions rp JOIN @RequestedRoles r ON r.Id=rp.RoleId
                WHERE rp.OrganizationId=@OrganizationId EXCEPT SELECT Code FROM @ActorPermissions)
            OR EXISTS(SELECT rp.PermissionCode FROM dbo.OrganizationMembershipRoles mr
                JOIN dbo.OrganizationRolePermissions rp ON rp.OrganizationId=mr.OrganizationId AND rp.RoleId=mr.RoleId
                WHERE mr.OrganizationId=@OrganizationId AND mr.UserId=@TargetUserId EXCEPT SELECT Code FROM @ActorPermissions))
            SET @Status=2;
        -- No directory lookup: administrators can update existing organization members only.
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.OrganizationMemberships WHERE OrganizationId=@OrganizationId AND UserId=@TargetUserId)
            SET @Status=3;
        IF @Status=0 AND @IsActive=1 AND NOT EXISTS(SELECT 1 FROM dbo.Users WHERE Id=@TargetUserId AND IsActive=1)
            SET @Status=3;
        IF @Status=0
        BEGIN
            UPDATE dbo.OrganizationMemberships SET IsActive=@IsActive WHERE OrganizationId=@OrganizationId AND UserId=@TargetUserId;
            IF @IsActive=0 DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@OrganizationId AND UserId=@TargetUserId;
            DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@OrganizationId AND UserId=@TargetUserId;
            INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT @OrganizationId,@TargetUserId,Id FROM @RequestedRoles;
            IF dbo.fn_OrganizationHasAdministrator(@OrganizationId)=0 SET @Status=5;
            ELSE
            BEGIN
                INSERT dbo.OrganizationRbacAudit(OrganizationId,ActorUserId,ActionCode,TargetId)
                    VALUES(@OrganizationId,@ActorUserId,'member.set',@TargetUserId);
                SET @Payload=N'true';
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
