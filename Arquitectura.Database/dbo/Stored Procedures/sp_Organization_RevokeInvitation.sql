CREATE PROCEDURE dbo.sp_Organization_RevokeInvitation
    @OrganizationId BIGINT, @ActorUserId INT, @InvitationId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @NowUtc DATETIME2;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        DECLARE @ActorPermissions TABLE(Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @ActorPermissions SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId);
            IF NOT EXISTS(SELECT 1 FROM @ActorPermissions WHERE Code='organizations.members.manage') SET @Status=2;
        END;

        DECLARE @ExpiresAtUtc DATETIME2;
        IF @Status=0
        BEGIN
            SELECT @ExpiresAtUtc=ExpiresAtUtc FROM dbo.OrganizationInvitations
            WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId
                AND ConsumedAtUtc IS NULL AND RevokedAtUtc IS NULL;
            IF @ExpiresAtUtc IS NULL OR @ExpiresAtUtc<=SYSUTCDATETIME() SET @Status=7;
        END;
        IF @Status=0 AND EXISTS(SELECT PermissionCode FROM dbo.OrganizationInvitationPermissions
            WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId EXCEPT SELECT Code FROM @ActorPermissions)
            SET @Status=2;
        SET @NowUtc=SYSUTCDATETIME();
        IF @Status=0 AND @ExpiresAtUtc<=@NowUtc SET @Status=7;
        IF @Status=0
        BEGIN
            UPDATE dbo.OrganizationInvitations SET RevokedAtUtc=@NowUtc
                WHERE OrganizationId=@OrganizationId AND InvitationId=@InvitationId;
            INSERT dbo.OrganizationRbacAudit(OrganizationId,ActorUserId,ActionCode,TargetId)
                VALUES(@OrganizationId,@ActorUserId,'invitation.revoke',@InvitationId);
            SET @Payload=N'true';
        END;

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
