CREATE PROCEDURE dbo.sp_User_ResetPassword
    @TokenHash NVARCHAR(71),
    @PasswordHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @UserId INT,@Fingerprint VARBINARY(32),@TokenExpiry DATETIME2,@Now DATETIME2;
    -- Advisory owner only; all authorization follows account -> token locks.
    SELECT @UserId=UserId FROM dbo.UserAccountTokens WITH (READUNCOMMITTED) WHERE TokenHash=@TokenHash AND Purpose=1;

    BEGIN TRANSACTION;
    SELECT @Fingerprint=HASHBYTES('SHA2_256',CONVERT(VARBINARY(510),Email))
        FROM dbo.Users WITH (XLOCK,HOLDLOCK) WHERE Id=@UserId AND IsActive=1;
    SELECT @TokenExpiry=ExpiresAt FROM dbo.UserAccountTokens WITH (XLOCK,HOLDLOCK,INDEX(PK_UserAccountTokens))
        WHERE UserId=@UserId AND Purpose=1 AND TokenHash=@TokenHash AND EmailFingerprint=@Fingerprint;
    SET @Now=SYSUTCDATETIME();
    IF @Fingerprint IS NULL OR @TokenExpiry IS NULL OR @TokenExpiry<=@Now
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    UPDATE dbo.Users
        SET PasswordHash=@PasswordHash,UpdatedAt=@Now,UpdatedBy=CONVERT(NVARCHAR(100),@UserId)
        WHERE Id=@UserId AND IsActive=1;
    DELETE dbo.UserAccountTokens WHERE UserId=@UserId AND Purpose=1 AND TokenHash=@TokenHash;
    DELETE dbo.UserSessions WHERE UserId=@UserId;
    -- A later index/target write may also wait. Do not commit if the
    -- credential deadline elapsed during mutations covered by this transaction.
    IF @TokenExpiry<=SYSUTCDATETIME()
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;
    COMMIT TRANSACTION;
    SELECT 1;
END
