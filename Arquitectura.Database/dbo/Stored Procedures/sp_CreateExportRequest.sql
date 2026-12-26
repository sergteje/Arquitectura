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
    @Format NVARCHAR(4) = N'csv',
    @OrganizationId BIGINT=NULL,@AccessMask TINYINT=0
AS
BEGIN
    SET NOCOUNT ON;

    SET XACT_ABORT ON;
    BEGIN TRANSACTION;
    -- Scope is immutable. New jobs demand the actual access class when created.
    IF @OrganizationId IS NULL
    BEGIN
        IF @AccessMask IS NULL OR @AccessMask<>0 OR @TableKey IS NULL OR @TableKey=N'LabRequests'
        BEGIN COMMIT TRANSACTION; SELECT 'FORBIDDEN' AS Outcome; RETURN; END;
    END
    ELSE
    BEGIN
        DECLARE @Active BIT,@Mask TINYINT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@UserId AND m.IsActive=1 AND u.IsActive=1)
        BEGIN COMMIT TRANSACTION; SELECT 'ORG_NOT_FOUND' AS Outcome; RETURN; END;
        SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@UserId);
        IF @TableKey<>N'LabRequests' OR @AccessMask IS NULL OR @AccessMask NOT IN (1,2,5,6) OR @Mask<>@AccessMask
        BEGIN COMMIT TRANSACTION; SELECT 'FORBIDDEN' AS Outcome; RETURN; END;
    END;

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
        (RequestId, UserId, OrganizationId, AccessMask, TableKey, FiltersJson, SortColumn, SortDirection, Search, SortingJson, Page, PageSize, AllFiltered, Format, Status, CreatedAt)
    VALUES
        (@RequestId, @UserId, @OrganizationId, @AccessMask, @TableKey, @FiltersJson, @SortColumn, @SortDirection, @Search, @SortingJson, @Page, @PageSize, @AllFiltered, @Format, 'Pending', GETUTCDATE());

    COMMIT TRANSACTION;
    SELECT 'CREATED' AS Outcome;
END
GO
