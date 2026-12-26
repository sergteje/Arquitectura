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
    IF @Purpose=1
    BEGIN
        SET @UserId=NULL;
        SELECT @UserId=Id FROM dbo.Users WHERE Email=@Email;
    END
    ELSE IF @Purpose IS NULL OR @Purpose<>2
        RETURN;

    DECLARE @Recipient NVARCHAR(255),@SessionExpiry DATETIME2,@CreatedAt DATETIME2,@Now DATETIME2;
    BEGIN TRANSACTION;
    SELECT @Recipient=Email FROM dbo.Users WITH (UPDLOCK,HOLDLOCK)
        WHERE Id=@UserId AND IsActive=1
          AND ((@Purpose=1 AND Email=@Email) OR (@Purpose=2 AND ISNULL(EmailConfirmed,0)=0));

    IF @Recipient IS NULL
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;

    IF @Purpose=2
        SELECT @SessionExpiry=ExpiresAt FROM dbo.UserSessions WITH (UPDLOCK,HOLDLOCK,INDEX(PK_UserSessions))
            WHERE UserId=@UserId AND SessionId=@SessionId;

    -- Lock the existing purpose row before time/expiry/cooldown checks too.
    -- A signed verification session may expire while this row is blocked.
    SELECT @CreatedAt=CreatedAt FROM dbo.UserAccountTokens WITH (XLOCK,HOLDLOCK,INDEX(PK_UserAccountTokens))
        WHERE UserId=@UserId AND Purpose=@Purpose;
    SET @Now=SYSUTCDATETIME();

    IF (@Purpose=2 AND (@SessionExpiry IS NULL OR @SessionExpiry<=@Now))
        OR (@CreatedAt IS NOT NULL AND @CreatedAt>DATEADD(MINUTE,-1,@Now))
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;

    DELETE dbo.UserAccountTokens WHERE UserId=@UserId AND Purpose=@Purpose;
    INSERT dbo.UserAccountTokens(UserId,Purpose,TokenHash,EmailFingerprint,CreatedAt,ExpiresAt)
        VALUES(@UserId,@Purpose,@TokenHash,HASHBYTES('SHA2_256',CONVERT(VARBINARY(510),@Recipient)),@Now,
            DATEADD(MINUTE,CASE @Purpose WHEN 1 THEN 15 ELSE 1440 END,@Now));

    IF @Purpose=2 AND @SessionExpiry<=SYSUTCDATETIME()
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;
    COMMIT TRANSACTION;
    SELECT @Recipient;
END
