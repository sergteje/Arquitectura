CREATE PROCEDURE dbo.sp_OrganizationNotifications_MarkRead
    @OrganizationId BIGINT, @ActorUserId INT, @NotificationId BIGINT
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
        DECLARE @Grants TABLE(Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @Grants SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId);
            IF NOT EXISTS(SELECT 1 FROM @Grants WHERE Code='notifications.read.own')
                OR NOT EXISTS(SELECT 1 FROM @Grants WHERE Code IN ('requests.read','requests.read.own'))
                SET @Status=2;
        END;
        IF @Status=0 AND (@NotificationId IS NULL OR @NotificationId<=0) SET @Status=4;
        IF @Status=0
        BEGIN
            DECLARE @Broad BIT=CASE WHEN EXISTS(SELECT 1 FROM @Grants WHERE Code='requests.read') THEN 1 ELSE 0 END;
            DECLARE @Own BIT=CASE WHEN EXISTS(SELECT 1 FROM @Grants WHERE Code='requests.read.own') THEN 1 ELSE 0 END;
            UPDATE n SET ReadAtUtc=COALESCE(n.ReadAtUtc,SYSUTCDATETIME())
            FROM dbo.OrganizationNotifications n JOIN dbo.LabRequests r ON r.OrganizationId=n.OrganizationId AND r.RequestId=n.RequestId
            WHERE n.OrganizationId=@OrganizationId AND n.NotificationId=@NotificationId AND n.RecipientUserId=@ActorUserId
                AND (@Broad=1 OR (@Own=1 AND r.CreatedByUserId=@ActorUserId));
            IF @@ROWCOUNT=0 SET @Status=3;
            ELSE SET @Payload=N'true';
        END;
        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
