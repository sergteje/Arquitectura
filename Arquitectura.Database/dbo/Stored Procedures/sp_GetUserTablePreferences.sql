-- =============================================
-- sp_GetUserTablePreferences
-- Reads one user's stored preferences for an active table
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetUserTablePreferences]
    @UserId INT,
    @TableKey NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        p.PreferencesJson,
        p.SchemaVersion,
        p.Revision,
        p.UpdatedAt
    FROM dbo.UserTablePreferences AS p
    INNER JOIN dbo.TableDefinitions AS t ON t.Id = p.TableId
    WHERE p.OrganizationId IS NULL AND p.AccessMask=0 AND p.UserId = @UserId
      AND t.TableKey = @TableKey
      AND t.IsActive = 1;
END
GO
