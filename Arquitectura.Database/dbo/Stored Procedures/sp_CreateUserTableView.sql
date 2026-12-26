-- =============================================
-- sp_CreateUserTableView
-- Creates a personal view, optionally shared with all users; Outcome: SAVED | NAME_CONFLICT
-- =============================================
CREATE PROCEDURE [dbo].[sp_CreateUserTableView]
    @UserId INT,
    @TableKey NVARCHAR(100),
    @Name NVARCHAR(100),
    @Description NVARCHAR(500) = NULL,
    @ConfigurationJson NVARCHAR(MAX),
    @IsDefault BIT = 0,
    @IsShared BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    IF @ConfigurationJson IS NULL OR ISJSON(@ConfigurationJson) = 0
    BEGIN
        RAISERROR('ConfigurationJson must be valid JSON.', 16, 1);
        RETURN;
    END

    DECLARE @TableId INT = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey AND TableKey<>N'LabRequests' AND IsActive = 1);
    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    IF EXISTS (
        SELECT 1
        FROM dbo.UserTableViews
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId AND Name = @Name
    )
    BEGIN
        SELECT 'NAME_CONFLICT' AS Outcome, CAST(NULL AS INT) AS Id;
        RETURN;
    END

    DECLARE @Now DATETIME = GETUTCDATE();

    BEGIN TRY
        BEGIN TRANSACTION;

        IF @IsDefault = 1
        BEGIN
            UPDATE dbo.UserTableViews
            SET IsDefault = 0, UpdatedAt = @Now
            WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId AND IsDefault = 1;
        END

        INSERT INTO dbo.UserTableViews
            (UserId, TableId, Name, Description, ConfigurationJson, IsDefault, IsShared, CreatedAt, UpdatedAt)
        VALUES
            (@UserId, @TableId, @Name, @Description, @ConfigurationJson, @IsDefault, @IsShared, @Now, @Now);

        DECLARE @NewId INT = SCOPE_IDENTITY();

        COMMIT TRANSACTION;
        SELECT 'SAVED' AS Outcome, @NewId AS Id;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;
        THROW;
    END CATCH
END
GO
