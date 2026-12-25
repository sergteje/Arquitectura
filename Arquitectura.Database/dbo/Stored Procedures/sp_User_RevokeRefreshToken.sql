CREATE PROCEDURE dbo.sp_User_RevokeRefreshToken
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE dbo.Users SET RefreshToken = NULL, RefreshTokenExpiresAt = NULL WHERE Id = @Id;
    SELECT @@ROWCOUNT;
END
