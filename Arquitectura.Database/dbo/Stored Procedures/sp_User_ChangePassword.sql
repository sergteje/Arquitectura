CREATE PROCEDURE dbo.sp_User_ChangePassword
    @UserId INT,
    @SessionId UNIQUEIDENTIFIER,
    @ExpectedPasswordHash NVARCHAR(500),
    @PasswordHash NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @ActiveUserId INT,@SessionExpiry DATETIME2,@Now DATETIME2;
    BEGIN TRANSACTION;

    -- Hold the verified account first, then the exact signed session. No
    -- credential predicate samples time while the row acquisition may block.
    SELECT @ActiveUserId=Id FROM dbo.Users WITH (XLOCK,HOLDLOCK)
        WHERE Id=@UserId AND IsActive=1 AND PasswordHash COLLATE Latin1_General_100_BIN2=@ExpectedPasswordHash;
    SELECT @SessionExpiry=ExpiresAt FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,INDEX(PK_UserSessions))
        WHERE UserId=@ActiveUserId AND SessionId=@SessionId;
    SET @Now=SYSUTCDATETIME();
    IF @ActiveUserId IS NULL OR @SessionExpiry IS NULL OR @SessionExpiry<=@Now
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    UPDATE dbo.Users
        SET PasswordHash=@PasswordHash,UpdatedAt=@Now,UpdatedBy=CONVERT(NVARCHAR(100),@UserId)
        WHERE Id=@ActiveUserId AND IsActive=1 AND PasswordHash COLLATE Latin1_General_100_BIN2=@ExpectedPasswordHash;
    IF @@ROWCOUNT<>1
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;

    DELETE dbo.UserAccountTokens WHERE UserId=@ActiveUserId AND Purpose=1;
    DELETE dbo.UserSessions WHERE UserId=@ActiveUserId;
    -- A later index/target write may also wait. Do not commit if the
    -- credential deadline elapsed during mutations covered by this transaction.
    IF @SessionExpiry<=SYSUTCDATETIME()
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT 0;
        RETURN;
    END;
    COMMIT TRANSACTION;
    SELECT 1;
END
