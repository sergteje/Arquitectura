CREATE PROCEDURE dbo.sp_User_RevokeRefreshToken
    @UserId INT,
    @SessionId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DELETE dbo.UserSessions WHERE UserId = @UserId AND SessionId = @SessionId;
    SELECT @@ROWCOUNT;
END
