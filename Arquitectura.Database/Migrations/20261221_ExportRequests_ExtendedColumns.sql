-- =============================================
-- Migration: ExportRequests extended query payload columns
-- Run this script on an existing database created before T7, before publishing
-- the updated database project. It is idempotent.
-- =============================================
SET NOCOUNT ON;

IF OBJECT_ID('dbo.ExportRequests', 'U') IS NOT NULL
BEGIN
    IF COL_LENGTH('dbo.ExportRequests', 'Search') IS NULL
        ALTER TABLE dbo.ExportRequests ADD Search NVARCHAR(200) NULL;
    IF COL_LENGTH('dbo.ExportRequests', 'SortingJson') IS NULL
        ALTER TABLE dbo.ExportRequests ADD SortingJson NVARCHAR(MAX) NULL;
    IF COL_LENGTH('dbo.ExportRequests', 'Page') IS NULL
        ALTER TABLE dbo.ExportRequests ADD Page INT NULL;
    IF COL_LENGTH('dbo.ExportRequests', 'PageSize') IS NULL
        ALTER TABLE dbo.ExportRequests ADD PageSize INT NULL;
    IF COL_LENGTH('dbo.ExportRequests', 'AllFiltered') IS NULL
        ALTER TABLE dbo.ExportRequests ADD AllFiltered BIT NOT NULL CONSTRAINT DF_ExportRequests_AllFiltered DEFAULT(0);

    IF NOT EXISTS (
        SELECT 1 FROM sys.check_constraints
        WHERE name = 'CK_ExportRequests_SortingJson'
          AND parent_object_id = OBJECT_ID('dbo.ExportRequests')
    )
        ALTER TABLE dbo.ExportRequests ADD CONSTRAINT CK_ExportRequests_SortingJson
            CHECK (SortingJson IS NULL OR ISJSON(SortingJson) = 1);
END
GO
