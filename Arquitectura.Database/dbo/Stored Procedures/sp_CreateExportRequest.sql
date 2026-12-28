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
    @OrganizationId BIGINT=NULL,@AccessMask TINYINT=0,@TraceParent VARCHAR(MAX)=NULL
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

    -- Trace metadata is optional and cannot reject a functional mutation.
    -- Validate before narrowing, including the two nonzero W3C identifiers.
    IF @TraceParent IS NOT NULL AND (
        DATALENGTH(@TraceParent)<>55 OR DATALENGTH(RTRIM(@TraceParent))<>55
        OR TRY_CONVERT(VARBINARY(16),SUBSTRING(@TraceParent,4,32),2) IS NULL
        OR TRY_CONVERT(VARBINARY(8),SUBSTRING(@TraceParent,37,16),2) IS NULL
        OR TRY_CONVERT(VARBINARY(1),RIGHT(@TraceParent,2),2) IS NULL
        OR LEFT(@TraceParent,3) COLLATE Latin1_General_100_BIN2<>'00-'
        OR SUBSTRING(@TraceParent,36,1)<>'-' OR SUBSTRING(@TraceParent,53,1)<>'-'
        OR SUBSTRING(@TraceParent,4,32) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR SUBSTRING(@TraceParent,37,16) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR RIGHT(@TraceParent,2) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR SUBSTRING(@TraceParent,4,32)=REPLICATE('0',32)
        OR SUBSTRING(@TraceParent,37,16)=REPLICATE('0',16))
        SET @TraceParent=NULL;

    INSERT INTO dbo.ExportRequests
        (RequestId, UserId, OrganizationId, AccessMask, TableKey, FiltersJson, SortColumn, SortDirection, Search, SortingJson, Page, PageSize, AllFiltered, Format, Status, CreatedAt, TraceParent)
    VALUES
        (@RequestId, @UserId, @OrganizationId, @AccessMask, @TableKey, @FiltersJson, @SortColumn, @SortDirection, @Search, @SortingJson, @Page, @PageSize, @AllFiltered, @Format, 'Pending', GETUTCDATE(), @TraceParent);

    COMMIT TRANSACTION;
    SELECT 'CREATED' AS Outcome;
END
GO
