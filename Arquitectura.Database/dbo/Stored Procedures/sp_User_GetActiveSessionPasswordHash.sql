CREATE PROCEDURE dbo.sp_User_GetActiveSessionPasswordHash
    @UserId INT,
    @SessionId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PasswordHash NVARCHAR(500);
    -- Separate reads avoid taking a session lock before a user lock. The
    -- write procedure rechecks both predicates atomically under update locks.
    SELECT @PasswordHash = PasswordHash FROM dbo.Users
        WHERE Id = @UserId AND IsActive = 1;

    SELECT @PasswordHash WHERE @PasswordHash IS NOT NULL AND EXISTS (
        SELECT 1 FROM dbo.UserSessions
        WHERE UserId = @UserId AND SessionId = @SessionId AND ExpiresAt > SYSUTCDATETIME()
    );
END
