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

    -- Materialize the actor's rows under the account-first lock order. A
    -- session row can itself block; evaluate expiry only AFTER these reads.
    DECLARE @Sessions TABLE (Id UNIQUEIDENTIFIER PRIMARY KEY, ExpiresAt DATETIME2);
    INSERT @Sessions SELECT SessionId, ExpiresAt FROM dbo.UserSessions WITH (UPDLOCK,HOLDLOCK)
        WHERE UserId = @ActiveUserId;

    SET @Now = SYSUTCDATETIME();
    IF @ActiveUserId IS NULL OR NOT EXISTS (
        SELECT 1 FROM @Sessions WHERE Id = @CurrentSessionId AND ExpiresAt > @Now
    )
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT Id, ExpiresAt, CONVERT(BIT, 0) AS IsCurrent FROM @Sessions WHERE 1 = 0;
        RETURN;
    END;

    SELECT Id, ExpiresAt, CONVERT(BIT, CASE WHEN Id = @CurrentSessionId THEN 1 ELSE 0 END) AS IsCurrent
    FROM @Sessions WHERE ExpiresAt > @Now
    ORDER BY IsCurrent DESC, ExpiresAt DESC, Id;

    COMMIT TRANSACTION;
END
