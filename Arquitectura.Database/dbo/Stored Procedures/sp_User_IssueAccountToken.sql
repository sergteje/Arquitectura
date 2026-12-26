CREATE PROCEDURE dbo.sp_User_IssueAccountToken
    @Purpose TINYINT,
    @TokenHash NVARCHAR(71),
    @Email NVARCHAR(255) = NULL,
    @UserId INT = NULL,
    @SessionId UNIQUEIDENTIFIER = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Purpose 1 is an anonymous reset request; purpose 2 derives identity
    -- from a signed session. Never use an address supplied by the verifier.
    IF @Purpose = 1
    BEGIN
        SET @UserId = NULL;
        SELECT @UserId = Id FROM dbo.Users WHERE Email = @Email;
    END
    ELSE IF @Purpose IS NULL OR @Purpose <> 2
        RETURN;

    DECLARE @Recipient NVARCHAR(255), @Now DATETIME2;
    BEGIN TRANSACTION;
    SELECT @Recipient = Email FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @UserId AND IsActive = 1
          AND ((@Purpose = 1 AND Email = @Email)
            OR (@Purpose = 2 AND ISNULL(EmailConfirmed, 0) = 0));

    IF @Recipient IS NULL OR (@Purpose = 2 AND NOT EXISTS (
        SELECT 1 FROM dbo.UserSessions WITH (UPDLOCK, HOLDLOCK)
        WHERE UserId = @UserId AND SessionId = @SessionId AND ExpiresAt > SYSUTCDATETIME()
    ))
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;

    SET @Now = SYSUTCDATETIME();
    -- Per-account/purpose cooldown prevents repeated dispatch and link churn.
    IF EXISTS (
        SELECT 1 FROM dbo.UserAccountTokens
        WHERE UserId = @UserId AND Purpose = @Purpose AND CreatedAt > DATEADD(MINUTE, -1, @Now)
    )
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;

    DELETE dbo.UserAccountTokens WHERE UserId = @UserId AND Purpose = @Purpose;
    INSERT dbo.UserAccountTokens (UserId, Purpose, TokenHash, EmailFingerprint, CreatedAt, ExpiresAt)
    VALUES (@UserId, @Purpose, @TokenHash, HASHBYTES('SHA2_256', CONVERT(VARBINARY(510), @Recipient)), @Now,
        DATEADD(MINUTE, CASE @Purpose WHEN 1 THEN 15 ELSE 1440 END, @Now));

    COMMIT TRANSACTION;
    SELECT @Recipient;
END
