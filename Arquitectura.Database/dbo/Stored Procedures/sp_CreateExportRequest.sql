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
    @SortDirection NVARCHAR(4) = 'asc',
    @Search NVARCHAR(200) = NULL,
    @SortingJson NVARCHAR(MAX) = NULL,
    @Page INT = NULL,
    @PageSize INT = NULL,
    @AllFiltered BIT = 0,
    @Format NVARCHAR(4) = N'csv'
AS
BEGIN
    SET NOCOUNT ON;

    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    DECLARE @LockResult INT;
    EXEC @LockResult = sys.sp_getapplock @Resource = 'DataTable.ExportQuota',
        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
    IF @LockResult < 0
        THROW 51000, 'Export quota lock unavailable.', 1;

    -- Serialize quota checks with inserts, including concurrent API calls.
    IF (SELECT COUNT(*) FROM dbo.ExportRequests WHERE UserId = @UserId AND Status IN ('Pending', 'Processing')) >= 3
       OR (SELECT COUNT(*) FROM dbo.ExportRequests WHERE UserId = @UserId AND CreatedAt >= DATEADD(DAY, -1, GETUTCDATE())) >= 10
       OR (SELECT COUNT(*) FROM dbo.ExportRequests WHERE CreatedAt >= DATEADD(DAY, -1, GETUTCDATE())) >= 100
    BEGIN
        COMMIT TRANSACTION;
        SELECT 'QUOTA' AS Outcome;
        RETURN;
    END;

    INSERT INTO dbo.ExportRequests
        (RequestId, UserId, TableKey, FiltersJson, SortColumn, SortDirection, Search, SortingJson, Page, PageSize, AllFiltered, Format, Status, CreatedAt)
    VALUES
        (@RequestId, @UserId, @TableKey, @FiltersJson, @SortColumn, @SortDirection, @Search, @SortingJson, @Page, @PageSize, @AllFiltered, @Format, 'Pending', GETUTCDATE());

    COMMIT TRANSACTION;
    SELECT 'CREATED' AS Outcome;
END
GO
