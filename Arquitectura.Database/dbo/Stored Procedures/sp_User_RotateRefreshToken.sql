CREATE PROCEDURE dbo.sp_User_RotateRefreshToken
    @OldHash NVARCHAR(71),
    @NewHash NVARCHAR(71),
    @ExpiresAt DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE s
       SET RefreshTokenHash = @NewHash, ExpiresAt = @ExpiresAt
       OUTPUT inserted.SessionId, inserted.UserId, u.Email
       FROM dbo.UserSessions AS s
       INNER JOIN dbo.Users AS u ON u.Id = s.UserId
       WHERE s.RefreshTokenHash = @OldHash
         AND s.ExpiresAt > SYSUTCDATETIME()
         AND u.IsActive = 1;
END
