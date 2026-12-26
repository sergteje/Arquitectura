-- =============================================
-- sp_GetUserTableViewById
-- Reads one view owned by the user or shared by another user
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
        CAST(CASE WHEN v.UserId = @UserId THEN v.IsDefault ELSE 0 END AS BIT) AS IsDefault,
        v.IsShared,
        CAST(CASE WHEN v.UserId = @UserId THEN 1 ELSE 0 END AS BIT) AS IsOwner,
        v.CreatedAt,
        v.UpdatedAt
    FROM dbo.UserTableViews AS v
    INNER JOIN dbo.TableDefinitions AS t ON t.Id = v.TableId
    WHERE v.OrganizationId IS NULL AND v.AccessMask=0 AND (v.UserId = @UserId OR v.IsShared = 1)
      AND v.Id = @Id
      AND t.IsActive = 1;
END
GO
