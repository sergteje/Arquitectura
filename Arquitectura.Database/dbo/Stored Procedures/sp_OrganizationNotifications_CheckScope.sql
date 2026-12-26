CREATE PROCEDURE dbo.sp_OrganizationNotifications_CheckScope
    @OrganizationId BIGINT, @ActorUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        ELSE IF NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='notifications.read.own')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                WHERE PermissionCode IN ('requests.read','requests.read.own')) SET @Status=2;
        ELSE SET @Payload=N'true';
        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
