-- =============================================
-- sp_UpdateUserTableView
-- Updates a personal view owned by the user; Outcome: SAVED | NOT_FOUND | NAME_CONFLICT
-- =============================================
CREATE PROCEDURE [dbo].[sp_UpdateUserTableView]
    @UserId INT,
    @Id INT,
    @Name NVARCHAR(100),
    @Description NVARCHAR(500) = NULL,
    @ConfigurationJson NVARCHAR(MAX),
    @IsShared BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    IF @ConfigurationJson IS NULL OR ISJSON(@ConfigurationJson) = 0
    BEGIN
        RAISERROR('ConfigurationJson must be valid JSON.', 16, 1);
        RETURN;
    END

    DECLARE @TableId INT = (
        SELECT v.TableId
        FROM dbo.UserTableViews AS v
        INNER JOIN dbo.TableDefinitions AS t ON t.Id = v.TableId
        WHERE v.OrganizationId IS NULL AND v.AccessMask=0 AND v.Id = @Id AND v.UserId = @UserId AND t.IsActive = 1
    );

    IF @TableId IS NULL
    BEGIN
        SELECT 'NOT_FOUND' AS Outcome, CAST(NULL AS INT) AS Id;
        RETURN;
    END

    IF EXISTS (
        SELECT 1
        FROM dbo.UserTableViews
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId AND Name = @Name AND Id <> @Id
    )
    BEGIN
        SELECT 'NAME_CONFLICT' AS Outcome, CAST(NULL AS INT) AS Id;
        RETURN;
    END

    UPDATE dbo.UserTableViews
    SET Name = @Name,
        Description = @Description,
        ConfigurationJson = @ConfigurationJson,
        IsShared = @IsShared,
        UpdatedAt = GETUTCDATE()
    WHERE OrganizationId IS NULL AND AccessMask=0 AND Id = @Id AND UserId = @UserId;

    SELECT 'SAVED' AS Outcome, @Id AS Id;
END
GO
