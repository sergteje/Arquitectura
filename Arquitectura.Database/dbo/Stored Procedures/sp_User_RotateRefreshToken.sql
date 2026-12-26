CREATE PROCEDURE dbo.sp_User_RotateRefreshToken
    @OldHash NVARCHAR(71),
    @NewHash NVARCHAR(71),
    @ExpiresAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @UserId INT,@Email NVARCHAR(255),@SessionId UNIQUEIDENTIFIER,@AdvisorySessionId UNIQUEIDENTIFIER,@CurrentExpiry DATETIME2,@Now DATETIME2;

    -- Advisory owner only, avoiding unique-index/cluster lock inversion.
    -- The exact old verifier is rechecked under account -> session locks.
    SELECT @UserId=UserId,@AdvisorySessionId=SessionId FROM dbo.UserSessions WITH (READUNCOMMITTED)
        WHERE RefreshTokenHash=@OldHash;

    BEGIN TRANSACTION;
    SELECT @Email=Email FROM dbo.Users WITH (UPDLOCK,HOLDLOCK)
        WHERE Id=@UserId AND IsActive=1;

    SELECT @SessionId=SessionId,@CurrentExpiry=ExpiresAt FROM dbo.UserSessions WITH (XLOCK,HOLDLOCK,INDEX(PK_UserSessions))
        WHERE UserId=@UserId AND SessionId=@AdvisorySessionId AND RefreshTokenHash=@OldHash;
    SET @Now=SYSUTCDATETIME();

    -- Buffer the exact existing receipt: never stream an OUTPUT row before
    -- the transaction succeeds. A later index write may itself block.
    DECLARE @Rotated TABLE (SessionId UNIQUEIDENTIFIER,UserId INT,Email NVARCHAR(255));
    UPDATE dbo.UserSessions
        SET RefreshTokenHash=@NewHash,ExpiresAt=@ExpiresAt
        OUTPUT inserted.SessionId,inserted.UserId,@Email INTO @Rotated
        WHERE UserId=@UserId AND SessionId=@SessionId AND @Email IS NOT NULL
            AND RefreshTokenHash=@OldHash AND @CurrentExpiry>@Now;

    IF EXISTS(SELECT 1 FROM @Rotated) AND @CurrentExpiry<=SYSUTCDATETIME()
    BEGIN
        ROLLBACK TRANSACTION;
        SELECT SessionId,UserId,Email FROM @Rotated WHERE 1=0;
        RETURN;
    END;
    COMMIT TRANSACTION;
    SELECT SessionId,UserId,Email FROM @Rotated;
END
