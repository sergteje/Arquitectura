CREATE PROCEDURE dbo.sp_User_ChangePassword
    @UserId INT,
    @SessionId UNIQUEIDENTIFIER,
    @ExpectedPasswordHash NVARCHAR(500),
    @PasswordHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;

    -- Serialize with StartSession: never overwrite a password changed since verification.
    UPDATE dbo.Users
        SET PasswordHash = @PasswordHash, UpdatedAt = SYSUTCDATETIME(),
            UpdatedBy = CONVERT(NVARCHAR(100), @UserId)
        WHERE Id = @UserId AND IsActive = 1
          AND PasswordHash COLLATE Latin1_General_100_BIN2 = @ExpectedPasswordHash;

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    -- The signed session must still be active. A concurrent logout wins or waits
    -- for this transaction; a stale session must not commit an account change.
    IF NOT EXISTS (
        SELECT 1 FROM dbo.UserSessions WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId AND SessionId = @SessionId AND ExpiresAt > SYSUTCDATETIME()
    )
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    DELETE dbo.UserAccountTokens WHERE UserId = @UserId AND Purpose = 1;
    DELETE dbo.UserSessions WHERE UserId = @UserId;
    COMMIT TRANSACTION;
    SELECT 1;
END
