-- =============================================
-- sp_GetTableDefinitions
-- Lists the active grid definitions available to clients
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetTableDefinitions]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        TableKey,
        DisplayName AS Title,
        Description,
        DefinitionVersion
    FROM dbo.TableDefinitions
    WHERE IsActive = 1
    ORDER BY DisplayName, TableKey;
END
GO
