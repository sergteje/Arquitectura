CREATE PROCEDURE dbo.sp_User_Create
    @Email NVARCHAR(255),
    @PasswordHash NVARCHAR(500),
    @FirstName NVARCHAR(100),
    @LastName NVARCHAR(100),
    @PhoneNumber NVARCHAR(50),
    @CreatedBy NVARCHAR(100),
    @SessionId UNIQUEIDENTIFIER = NULL,
    @RefreshTokenHash NVARCHAR(71) = NULL,
    @ExpiresAt DATETIME2 = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    INSERT dbo.Users(Email, PasswordHash, FirstName, LastName, PhoneNumber, CreatedBy)
    VALUES (@Email, @PasswordHash, @FirstName, @LastName, @PhoneNumber, @CreatedBy);
    DECLARE @UserId INT = CONVERT(INT, SCOPE_IDENTITY());
    IF @SessionId IS NOT NULL
        INSERT dbo.UserSessions(SessionId, UserId, RefreshTokenHash, ExpiresAt)
        VALUES (@SessionId, @UserId, @RefreshTokenHash, @ExpiresAt);
    COMMIT TRANSACTION;
    SELECT @UserId;
END
