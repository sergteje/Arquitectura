CREATE PROCEDURE dbo.sp_User_RevokeRefreshToken
    @UserId INT,
    @SessionId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @ExistingUserId INT, @Revoked INT;

    BEGIN TRANSACTION;
    -- Serialize all mutations of a user's refresh sessions in the same
    -- account -> session order as login, rotation and password change.
    SELECT @ExistingUserId = Id FROM dbo.Users WITH (UPDLOCK, HOLDLOCK)
        WHERE Id = @UserId;

    DELETE dbo.UserSessions WHERE UserId = @ExistingUserId AND SessionId = @SessionId;
    SET @Revoked = @@ROWCOUNT;
    COMMIT TRANSACTION;
    SELECT @Revoked;
END
