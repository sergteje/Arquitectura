-- =============================================
-- sp_GetUserTableViews
-- Lists the user's own views plus views shared by other users for an active table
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
        CAST(CASE WHEN v.UserId = @UserId THEN v.IsDefault ELSE 0 END AS BIT) AS IsDefault,
        v.IsShared,
        CAST(CASE WHEN v.UserId = @UserId THEN 1 ELSE 0 END AS BIT) AS IsOwner,
        v.CreatedAt,
        v.UpdatedAt
    FROM dbo.UserTableViews AS v
    INNER JOIN dbo.TableDefinitions AS t ON t.Id = v.TableId
    WHERE v.OrganizationId IS NULL AND v.AccessMask=0 AND (v.UserId = @UserId OR v.IsShared = 1)
      AND t.TableKey = @TableKey
      AND t.IsActive = 1
    ORDER BY CASE WHEN v.UserId = @UserId THEN 0 ELSE 1 END, v.Name, v.Id;
END
GO
