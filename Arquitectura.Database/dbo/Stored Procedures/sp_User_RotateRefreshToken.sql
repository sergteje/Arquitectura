CREATE PROCEDURE dbo.sp_User_RotateRefreshToken
    @OldHash NVARCHAR(71),
    @NewHash NVARCHAR(71),
    @ExpiresAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @UserId INT, @Email NVARCHAR(255);

    -- Advisory owner lookup only: a locking read of the unique hash index
    -- can deadlock with the cluster/index update of another rotation.
    -- No authorization decision depends on this read. The account and
    -- exact hash/owner/expiry are rechecked under the transaction below.
    SELECT @UserId = UserId FROM dbo.UserSessions WITH (READUNCOMMITTED)
        WHERE RefreshTokenHash = @OldHash;

    BEGIN TRANSACTION;
    SELECT @Email = Email FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @UserId AND IsActive = 1;

    UPDATE dbo.UserSessions
       SET RefreshTokenHash = @NewHash, ExpiresAt = @ExpiresAt
       OUTPUT inserted.SessionId, inserted.UserId, @Email AS Email
       WHERE UserId = @UserId AND @Email IS NOT NULL AND RefreshTokenHash = @OldHash
         AND ExpiresAt > SYSUTCDATETIME();

    COMMIT TRANSACTION;
END
