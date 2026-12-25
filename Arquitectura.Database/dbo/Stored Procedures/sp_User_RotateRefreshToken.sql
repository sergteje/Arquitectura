CREATE PROCEDURE dbo.sp_User_RotateRefreshToken
    @OldHash NVARCHAR(500),
    @NewHash NVARCHAR(500),
    @ExpiresAt DATETIME
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users
        SET RefreshToken = @NewHash, RefreshTokenExpiresAt = @ExpiresAt
        OUTPUT inserted.Id, inserted.Email
        WHERE RefreshToken COLLATE Latin1_General_100_BIN2 = @OldHash
          AND RefreshTokenExpiresAt > SYSUTCDATETIME()
          AND IsActive = 1;
END
