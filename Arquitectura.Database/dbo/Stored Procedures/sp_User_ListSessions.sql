CREATE PROCEDURE dbo.sp_User_ListSessions
    @UserId INT,
    @CurrentSessionId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @ActiveUserId INT, @Now DATETIME2;

    BEGIN TRANSACTION;
    SELECT @ActiveUserId = Id FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @UserId AND IsActive = 1;

    SET @Now = SYSUTCDATETIME();
    -- Sensitive session metadata requires a still-active signed session.
    IF @ActiveUserId IS NULL OR NOT EXISTS (
        SELECT 1 FROM dbo.UserSessions
        WHERE UserId = @ActiveUserId AND SessionId = @CurrentSessionId AND ExpiresAt > @Now
    )
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT SessionId AS Id, ExpiresAt, CONVERT(BIT, 0) AS IsCurrent
        FROM dbo.UserSessions WHERE 1 = 0;
        RETURN;
    END;

    SELECT SessionId AS Id, ExpiresAt,
        CONVERT(BIT, CASE WHEN SessionId = @CurrentSessionId THEN 1 ELSE 0 END) AS IsCurrent
    FROM dbo.UserSessions
    WHERE UserId = @ActiveUserId AND ExpiresAt > @Now
    ORDER BY IsCurrent DESC, ExpiresAt DESC, SessionId;

    COMMIT TRANSACTION;
END
