CREATE PROCEDURE dbo.sp_User_RevokeSessions
    @UserId INT,
    @CurrentSessionId UNIQUEIDENTIFIER,
    @Mode TINYINT,
    @TargetSessionId UNIQUEIDENTIFIER = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- 0: stale actor; 1: succeeded; 2: target unavailable; 3: invalid mode.
    IF @Mode IS NULL OR @Mode NOT IN (1, 2, 3)
        OR (@Mode = 1 AND (@TargetSessionId IS NULL OR @TargetSessionId = '00000000-0000-0000-0000-000000000000'))
        OR (@Mode IN (2, 3) AND @TargetSessionId IS NOT NULL)
    BEGIN
        SELECT 3;
        RETURN;
    END;

    DECLARE @ActiveUserId INT, @Now DATETIME2;
    BEGIN TRANSACTION;
    SELECT @ActiveUserId = Id FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @UserId AND IsActive = 1;

    SET @Now = SYSUTCDATETIME();
    IF @ActiveUserId IS NULL OR NOT EXISTS (
        SELECT 1 FROM dbo.UserSessions WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @ActiveUserId AND SessionId = @CurrentSessionId AND ExpiresAt > @Now
    )
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    IF @Mode = 1
    BEGIN
        DELETE dbo.UserSessions
        WHERE UserId = @ActiveUserId AND SessionId = @TargetSessionId AND ExpiresAt > @Now;

        IF @@ROWCOUNT = 0
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT 2; -- missing, expired and foreign targets are indistinguishable
            RETURN;
        END;
    END
    ELSE IF @Mode = 2
        DELETE dbo.UserSessions WHERE UserId = @ActiveUserId AND SessionId <> @CurrentSessionId;
    ELSE
        DELETE dbo.UserSessions WHERE UserId = @ActiveUserId;

    COMMIT TRANSACTION;
    SELECT 1;
END
