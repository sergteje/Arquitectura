-- =============================================
-- sp_GetUserTableViewById
-- Reads one personal view owned by the user
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetUserTableViewById]
    @UserId INT,
    @Id INT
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
      AND v.Id = @Id
      AND t.IsActive = 1;
END
GO
