-- =============================================
-- sp_GetUserTableViews
-- Lists one user's personal views for an active table
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetUserTableViews]
    @UserId INT,
    @TableKey NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        v.Id,
        t.TableKey,
        v.Name,
        v.Description,
        v.ConfigurationJson,
        v.IsDefault,
        v.IsShared,
        v.CreatedAt,
        v.UpdatedAt
    FROM dbo.UserTableViews AS v
    INNER JOIN dbo.TableDefinitions AS t ON t.Id = v.TableId
    WHERE v.UserId = @UserId
      AND t.TableKey = @TableKey
      AND t.IsActive = 1
    ORDER BY v.Name, v.Id;
END
GO
