CREATE PROCEDURE dbo.sp_OrganizationNotifications_Read
    @OrganizationId BIGINT, @ActorUserId INT, @BeforeId BIGINT=NULL, @Limit INT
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
        IF @Status=0 AND (@Limit IS NULL OR @Limit<1 OR @Limit>100 OR @BeforeId<=0) SET @Status=4;
        IF @Status=0
        BEGIN
            DECLARE @Broad BIT=CASE WHEN EXISTS(SELECT 1 FROM @Grants WHERE Code='requests.read') THEN 1 ELSE 0 END;
            DECLARE @Own BIT=CASE WHEN EXISTS(SELECT 1 FROM @Grants WHERE Code='requests.read.own') THEN 1 ELSE 0 END;
            DECLARE @Page TABLE(NotificationId BIGINT PRIMARY KEY,RequestId BIGINT,KindCode VARCHAR(32),OccurredAtUtc DATETIME2(7),ReadAtUtc DATETIME2(7));
            INSERT @Page
            SELECT TOP(@Limit+1) n.NotificationId,n.RequestId,n.KindCode,n.OccurredAtUtc,n.ReadAtUtc
            FROM dbo.OrganizationNotifications n JOIN dbo.LabRequests r ON r.OrganizationId=n.OrganizationId AND r.RequestId=n.RequestId
            WHERE n.OrganizationId=@OrganizationId AND n.RecipientUserId=@ActorUserId
                AND (@Broad=1 OR (@Own=1 AND r.CreatedByUserId=@ActorUserId))
                AND (@BeforeId IS NULL OR n.NotificationId<@BeforeId)
            ORDER BY n.NotificationId DESC;
            DECLARE @Next BIGINT=NULL;
            IF (SELECT COUNT(*) FROM @Page)>@Limit
            BEGIN
                DELETE @Page WHERE NotificationId=(SELECT MIN(NotificationId) FROM @Page);
                SELECT @Next=MIN(NotificationId) FROM @Page;
            END;
            DECLARE @Unread BIGINT;
            SELECT @Unread=COUNT_BIG(*) FROM dbo.OrganizationNotifications n
            JOIN dbo.LabRequests r ON r.OrganizationId=n.OrganizationId AND r.RequestId=n.RequestId
            WHERE n.OrganizationId=@OrganizationId AND n.RecipientUserId=@ActorUserId
                AND n.ReadAtUtc IS NULL AND (@Broad=1 OR (@Own=1 AND r.CreatedByUserId=@ActorUserId));
            SET @Payload=(SELECT
                JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),NotificationId) AS notificationId,
                    CONVERT(VARCHAR(20),RequestId) AS requestId,KindCode AS kindCode,
                    CONVERT(VARCHAR(33),OccurredAtUtc,126)+'Z' AS occurredAtUtc,
                    CAST(CASE WHEN ReadAtUtc IS NULL THEN 0 ELSE 1 END AS BIT) AS isRead
                    FROM @Page ORDER BY NotificationId DESC FOR JSON PATH),N'[]')) AS items,
                CONVERT(VARCHAR(20),@Next) AS nextBeforeId,CONVERT(VARCHAR(20),@Unread) AS unreadCount
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER);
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
