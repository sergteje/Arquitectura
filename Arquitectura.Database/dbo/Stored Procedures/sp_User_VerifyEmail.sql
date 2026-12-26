CREATE PROCEDURE dbo.sp_User_VerifyEmail
    @TokenHash NVARCHAR(71)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @UserId INT;
    -- Advisory owner only; the transaction rechecks purpose, exact verifier,
    -- active account, expiry and email fingerprint under the user lock.
    SELECT @UserId = UserId FROM dbo.UserAccountTokens WITH (READUNCOMMITTED) WHERE TokenHash = @TokenHash AND Purpose = 2;

    BEGIN TRANSACTION;
    UPDATE dbo.Users
        SET EmailConfirmed = 1, UpdatedAt = SYSUTCDATETIME(),
            UpdatedBy = CONVERT(NVARCHAR(100), @UserId)
        WHERE Id = @UserId AND IsActive = 1;

    IF @@ROWCOUNT = 0 OR NOT EXISTS (
        SELECT 1 FROM dbo.UserAccountTokens WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId AND Purpose = 2 AND TokenHash = @TokenHash AND ExpiresAt > SYSUTCDATETIME()
          AND EmailFingerprint = (SELECT HASHBYTES('SHA2_256', CONVERT(VARBINARY(510), Email)) FROM dbo.Users WHERE Id = @UserId)
    )
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    DELETE dbo.UserAccountTokens WHERE UserId = @UserId AND Purpose = 2;
    COMMIT TRANSACTION;
    SELECT 1;
END
