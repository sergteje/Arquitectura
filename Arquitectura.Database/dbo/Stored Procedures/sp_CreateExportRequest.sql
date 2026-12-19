-- =============================================
-- sp_CreateExportRequest
-- Creates a pending export request
-- =============================================
CREATE PROCEDURE [dbo].[sp_CreateExportRequest]
    @RequestId UNIQUEIDENTIFIER,
    @UserId INT,
    @TableKey NVARCHAR(100),
    @FiltersJson NVARCHAR(MAX) = '{}',
    @SortColumn NVARCHAR(100) = NULL,
    @SortDirection NVARCHAR(4) = 'asc'
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ExportRequests
        (RequestId, UserId, TableKey, FiltersJson, SortColumn, SortDirection, Status, CreatedAt)
    VALUES
        (@RequestId, @UserId, @TableKey, @FiltersJson, @SortColumn, @SortDirection, 'Pending', GETUTCDATE());

    SELECT @RequestId AS RequestId;
END
GO
