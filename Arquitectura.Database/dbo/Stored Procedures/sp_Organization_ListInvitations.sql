CREATE PROCEDURE dbo.sp_Organization_ListInvitations
    @OrganizationId BIGINT, @ActorUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @NowUtc DATETIME2;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        -- Observe expiry after acquiring the shared RBAC organization lock.
        SET @NowUtc=SYSUTCDATETIME();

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

        IF @Status=0
            SET @Payload=(
                SELECT TOP(100) CONVERT(VARCHAR(20),i.InvitationId) AS invitationId,
                    i.TargetUserId AS targetUserId,i.IssuerUserId AS issuerUserId,
                    CONVERT(VARCHAR(33),i.ExpiresAtUtc,126)+'Z' AS expiresAtUtc,
                    CASE WHEN i.ConsumedAtUtc IS NOT NULL THEN 'consumed'
                         WHEN i.RevokedAtUtc IS NOT NULL THEN 'revoked'
                         WHEN i.ExpiresAtUtc<=@NowUtc THEN 'expired' ELSE 'pending' END AS state,
                    JSON_QUERY((SELECT CONVERT(VARCHAR(20),ir.RoleId) AS roleId FROM dbo.OrganizationInvitationRoles ir
                        WHERE ir.OrganizationId=i.OrganizationId AND ir.InvitationId=i.InvitationId
                        ORDER BY ir.RoleId FOR JSON PATH)) AS roles
                FROM dbo.OrganizationInvitations i WHERE i.OrganizationId=@OrganizationId
                ORDER BY i.InvitationId DESC FOR JSON PATH);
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
