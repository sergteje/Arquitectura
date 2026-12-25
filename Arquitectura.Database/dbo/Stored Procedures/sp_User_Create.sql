-- sp_User_Create: Create a new user
CREATE PROCEDURE sp_User_Create
    @Email NVARCHAR(255),
    @PasswordHash NVARCHAR(500),
    @FirstName NVARCHAR(100),
    @LastName NVARCHAR(100),
    @PhoneNumber NVARCHAR(50),
    @CreatedBy NVARCHAR(100),
    @RefreshToken NVARCHAR(500) = NULL,
    @RefreshTokenExpiresAt DATETIME = NULL
AS
BEGIN
    INSERT INTO Users (Email, PasswordHash, FirstName, LastName, PhoneNumber, CreatedBy, RefreshToken, RefreshTokenExpiresAt)
    VALUES (@Email, @PasswordHash, @FirstName, @LastName, @PhoneNumber, @CreatedBy, @RefreshToken, @RefreshTokenExpiresAt);

    SELECT SCOPE_IDENTITY();
END