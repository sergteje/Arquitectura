-- =============================================
-- Migration: legacy UserTablePreferences -> PreferencesJson
-- Run this script on an existing database that still has the legacy
-- UserTablePreferences columns (VisibleColumns, ActiveFilters, FilterValues,
-- SortConfig, PageSize) BEFORE publishing the updated database project.
-- The script is idempotent: it only backfills rows whose PreferencesJson is NULL,
-- and it is a no-op once the legacy columns have been removed.
-- =============================================
SET NOCOUNT ON;

IF OBJECT_ID('dbo.UserTablePreferences', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.UserTablePreferences', 'VisibleColumns') IS NOT NULL
BEGIN
    EXEC sp_executesql N'
        IF COL_LENGTH(''dbo.UserTablePreferences'', ''PreferencesJson'') IS NULL
            ALTER TABLE dbo.UserTablePreferences ADD PreferencesJson NVARCHAR(MAX) NULL;
        IF COL_LENGTH(''dbo.UserTablePreferences'', ''SchemaVersion'') IS NULL
            ALTER TABLE dbo.UserTablePreferences ADD SchemaVersion INT NULL;
        IF COL_LENGTH(''dbo.UserTablePreferences'', ''Revision'') IS NULL
            ALTER TABLE dbo.UserTablePreferences ADD Revision INT NULL;
        IF COL_LENGTH(''dbo.UserTablePreferences'', ''CreatedAt'') IS NULL
            ALTER TABLE dbo.UserTablePreferences ADD CreatedAt DATETIME NULL;
    ';

    EXEC sp_executesql N'
        DECLARE @Id INT, @TableId INT, @VisibleColumns NVARCHAR(MAX), @ActiveFilters NVARCHAR(MAX),
                @FilterValues NVARCHAR(MAX), @SortConfig NVARCHAR(MAX), @PageSize INT, @UpdatedAt DATETIME;
        DECLARE @ColumnsJson NVARCHAR(MAX), @SortingJson NVARCHAR(MAX), @SortColumn NVARCHAR(100),
                @SortDirection NVARCHAR(10), @Active NVARCHAR(MAX), @Values NVARCHAR(MAX),
                @Page INT, @Json NVARCHAR(MAX);
        DECLARE @VisibleInput TABLE (ColumnKey NVARCHAR(100) NOT NULL PRIMARY KEY, Position INT NOT NULL);

        DECLARE prefs_cursor CURSOR LOCAL FAST_FORWARD FOR
            SELECT Id, TableId, VisibleColumns, ActiveFilters, FilterValues, SortConfig, PageSize, UpdatedAt
            FROM dbo.UserTablePreferences
            WHERE PreferencesJson IS NULL;

        OPEN prefs_cursor;
        FETCH NEXT FROM prefs_cursor INTO @Id, @TableId, @VisibleColumns, @ActiveFilters, @FilterValues, @SortConfig, @PageSize, @UpdatedAt;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            DELETE FROM @VisibleInput;
            INSERT INTO @VisibleInput (ColumnKey, Position)
            SELECT [value], MIN(CAST([key] AS INT))
            FROM OPENJSON(CASE WHEN @VisibleColumns IS NOT NULL AND ISJSON(@VisibleColumns) = 1 AND LEFT(LTRIM(@VisibleColumns), 1) = ''['' THEN @VisibleColumns ELSE ''[]'' END)
            WHERE [type] = 1
            GROUP BY [value];

            SELECT @ColumnsJson = (
                SELECT
                    x.ColumnKey AS [key],
                    x.IsVisible AS [visible],
                    x.[Order] AS [order],
                    x.Width AS [width],
                    CAST(NULL AS NVARCHAR(10)) AS [pinned]
                FROM (
                    SELECT
                        c.ColumnKey,
                        CASE WHEN v.ColumnKey IS NOT NULL THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsVisible,
                        ROW_NUMBER() OVER (
                            ORDER BY CASE WHEN v.ColumnKey IS NOT NULL THEN 0 ELSE 1 END,
                                     v.Position,
                                     c.SortOrder,
                                     c.ColumnKey) AS [Order],
                        c.Width
                    FROM dbo.TableColumns AS c
                    LEFT JOIN @VisibleInput AS v ON v.ColumnKey = c.ColumnKey
                    WHERE c.TableId = @TableId
                ) AS x
                ORDER BY x.[Order]
                FOR JSON PATH, INCLUDE_NULL_VALUES
            );

            SET @SortColumn = NULL;
            SET @SortDirection = ''asc'';
            IF @SortConfig IS NOT NULL AND ISJSON(@SortConfig) = 1
                SELECT @SortColumn = JSON_VALUE(@SortConfig, ''$.column''),
                       @SortDirection = ISNULL(JSON_VALUE(@SortConfig, ''$.direction''), ''asc'');

            SET @SortingJson = ''[]'';
            IF @SortColumn IS NOT NULL
                SELECT @SortingJson = (
                    SELECT
                        @SortColumn AS [id],
                        CASE WHEN LOWER(@SortDirection) = ''desc'' THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [desc]
                    FOR JSON PATH
                );

            SET @Active = CASE WHEN @ActiveFilters IS NOT NULL AND ISJSON(@ActiveFilters) = 1 THEN @ActiveFilters ELSE ''[]'' END;
            SET @Values = CASE WHEN @FilterValues IS NOT NULL AND ISJSON(@FilterValues) = 1 THEN @FilterValues ELSE ''{}'' END;
            SET @Page = ISNULL(@PageSize, 10);
            SET @Json = ''{"schemaVersion":1,"columns":'' + ISNULL(@ColumnsJson, ''[]'')
                + '',"sorting":'' + @SortingJson
                + '',"density":"comfortable","pageSize":'' + CAST(@Page AS NVARCHAR(20))
                + '',"legacy":{"activeFilters":'' + @Active + '',"filterValues":'' + @Values + ''}}'';

            UPDATE dbo.UserTablePreferences
            SET PreferencesJson = @Json,
                SchemaVersion = 1,
                Revision = 1,
                CreatedAt = ISNULL(@UpdatedAt, GETUTCDATE()),
                UpdatedAt = ISNULL(@UpdatedAt, GETUTCDATE())
            WHERE Id = @Id;

            FETCH NEXT FROM prefs_cursor INTO @Id, @TableId, @VisibleColumns, @ActiveFilters, @FilterValues, @SortConfig, @PageSize, @UpdatedAt;
        END

        CLOSE prefs_cursor;
        DEALLOCATE prefs_cursor;
    ';
END
GO
