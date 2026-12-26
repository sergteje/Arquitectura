CREATE PROCEDURE dbo.sp_Organization_AcceptInvitation
    @OrganizationId BIGINT, @ActorUserId INT, @TokenHash BINARY(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @NowUtc DATETIME2;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(SELECT 1 FROM dbo.Users WHERE Id=@ActorUserId AND IsActive=1)
            SET @Status=7;

        DECLARE @InvitationId BIGINT, @IssuerUserId INT, @ExpiresAtUtc DATETIME2;
        IF @Status=0
        BEGIN
            SELECT @InvitationId=InvitationId,@IssuerUserId=IssuerUserId,@ExpiresAtUtc=ExpiresAtUtc
            FROM dbo.OrganizationInvitations
            WHERE OrganizationId=@OrganizationId AND TokenHash=@TokenHash AND TargetUserId=@ActorUserId AND TargetEligibleAtIssue=1
                AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL;
            IF @InvitationId IS NULL OR @ExpiresAtUtc<=SYSUTCDATETIME() SET @Status=7;
        END;
        DECLARE @IssuerPermissions TABLE(Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @IssuerPermissions SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@IssuerUserId);
            IF NOT EXISTS(SELECT 1 FROM @IssuerPermissions WHERE Code='organizations.members.manage') SET @Status=7;
        END;
        -- Existing, missing, expired, wrong actor, revoked, changed role or lost issuer grant
        -- all return the same unavailable result; acceptance never modifies an existing membership.
        IF @Status=0 AND (
            EXISTS(SELECT 1 FROM dbo.OrganizationMemberships WHERE OrganizationId=@OrganizationId AND UserId=@ActorUserId)
            OR EXISTS(SELECT PermissionCode FROM dbo.OrganizationInvitationPermissions WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId
                EXCEPT SELECT Code FROM @IssuerPermissions)
            OR EXISTS(SELECT ir.RoleId FROM dbo.OrganizationInvitationRoles ir WHERE ir.OrganizationId=@OrganizationId AND ir.InvitationId=@InvitationId
                EXCEPT SELECT RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=@OrganizationId)
            OR EXISTS(SELECT RoleId,PermissionCode FROM dbo.OrganizationInvitationPermissions
                    WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId
                EXCEPT
                SELECT rp.RoleId,rp.PermissionCode FROM dbo.OrganizationRolePermissions rp JOIN dbo.OrganizationInvitationRoles ir
                    ON ir.OrganizationId=rp.OrganizationId AND ir.RoleId=rp.RoleId
                    WHERE ir.OrganizationId=@OrganizationId AND ir.InvitationId=@InvitationId)
            OR EXISTS(SELECT rp.RoleId,rp.PermissionCode FROM dbo.OrganizationRolePermissions rp JOIN dbo.OrganizationInvitationRoles ir
                    ON ir.OrganizationId=rp.OrganizationId AND ir.RoleId=rp.RoleId
                    WHERE ir.OrganizationId=@OrganizationId AND ir.InvitationId=@InvitationId
                EXCEPT
                SELECT RoleId,PermissionCode FROM dbo.OrganizationInvitationPermissions WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId)
            OR dbo.fn_OrganizationHasAdministrator(@OrganizationId)=0)
            SET @Status=7;
        -- The org lock serializes RBAC, not every Users-row lock. Sample SQL time again
        -- after the signed-target, issuer, role and membership reads have completed.
        SET @NowUtc=SYSUTCDATETIME();
        IF @Status=0 AND @ExpiresAtUtc<=@NowUtc SET @Status=7;
        IF @Status=0
        BEGIN
            INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES(@OrganizationId,@ActorUserId,1);
            INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
                SELECT @OrganizationId,@ActorUserId,RoleId FROM dbo.OrganizationInvitationRoles
                WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId;
            UPDATE dbo.OrganizationInvitations SET ConsumedAtUtc=@NowUtc
                WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId;
            INSERT dbo.OrganizationRbacAudit(OrganizationId,ActorUserId,ActionCode,TargetId)
                VALUES(@OrganizationId,@ActorUserId,'invitation.accept',@InvitationId);
            SET @Payload=(SELECT CONVERT(VARCHAR(20),@OrganizationId) AS organizationId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        END;

        -- Even writes can wait on independent constraints. Never commit an expired admission.
        IF @Status=0 AND @ExpiresAtUtc<=SYSUTCDATETIME()
        BEGIN
            SET @Status=7;
            SET @Payload=NULL;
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
