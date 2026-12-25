CREATE PROCEDURE dbo.sp_User_StartSession
    @UserId INT,
    @ExpectedPasswordHash NVARCHAR(500),
    @PasswordHash NVARCHAR(500),
    @SessionId UNIQUEIDENTIFIER,
    @RefreshTokenHash NVARCHAR(71),
    @ExpiresAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    -- The account must still be active and have the password verified by the caller.
    UPDATE dbo.Users
        SET PasswordHash = @PasswordHash, LastLoginAt = SYSUTCDATETIME(),
            UpdatedAt = SYSUTCDATETIME()
        WHERE Id = @UserId AND IsActive = 1
          AND PasswordHash COLLATE Latin1_General_100_BIN2 = @ExpectedPasswordHash;

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    DELETE dbo.UserSessions WHERE UserId = @UserId AND ExpiresAt <= SYSUTCDATETIME();
    INSERT dbo.UserSessions(SessionId, UserId, RefreshTokenHash, ExpiresAt)
    VALUES (@SessionId, @UserId, @RefreshTokenHash, @ExpiresAt);
    COMMIT TRANSACTION;
    SELECT 1;
END
