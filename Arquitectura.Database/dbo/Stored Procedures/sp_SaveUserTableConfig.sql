-- =============================================
-- sp_SaveUserTableConfig
-- Guarda preferencias de usuario (proyección heredada sobre PreferencesJson, con auditoría)
-- =============================================
CREATE PROCEDURE [dbo].[sp_SaveUserTableConfig]
    @UserId INT,
    @TableKey NVARCHAR(100),
    @VisibleColumns NVARCHAR(MAX),
    @ActiveFilters NVARCHAR(MAX),
    @FilterValues NVARCHAR(MAX),
    @SortConfig NVARCHAR(MAX),
    @PageSize INT
AS
BEGIN
    SET NOCOUNT ON;

    -- Obtener TableId
    DECLARE @TableId INT = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey);
    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    -- Construir las columnas visibles en el orden recibido, sin duplicados
    DECLARE @VisibleInput TABLE (
        ColumnKey NVARCHAR(100) NOT NULL PRIMARY KEY,
        Position INT NOT NULL
    );

    INSERT INTO @VisibleInput (ColumnKey, Position)
    SELECT [value], MIN(CAST([key] AS INT))
    FROM OPENJSON(CASE WHEN ISJSON(@VisibleColumns) = 1 AND LEFT(LTRIM(@VisibleColumns), 1) = '[' THEN @VisibleColumns ELSE '[]' END)
    WHERE [type] = 1
    GROUP BY [value];

    DECLARE @ColumnsJson NVARCHAR(MAX) = (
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
            WHERE c.TableId = @TableId AND c.IsActive = 1
        ) AS x
        ORDER BY x.[Order]
        FOR JSON PATH, INCLUDE_NULL_VALUES
    );

    -- Construir la ordenación preferida a partir del contrato heredado
    DECLARE @SortColumn NVARCHAR(100) = NULL;
    DECLARE @SortDirection NVARCHAR(10) = 'asc';

    IF ISJSON(@SortConfig) = 1
    BEGIN
        SELECT
            @SortColumn = JSON_VALUE(@SortConfig, '$.column'),
            @SortDirection = ISNULL(JSON_VALUE(@SortConfig, '$.direction'), 'asc');
    END

    DECLARE @SortingJson NVARCHAR(MAX) = '[]';
    IF @SortColumn IS NOT NULL
    BEGIN
        SELECT @SortingJson = (
            SELECT
                @SortColumn AS [id],
                CASE WHEN LOWER(@SortDirection) = 'desc' THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS [desc]
            FOR JSON PATH
        );
    END

    DECLARE @LegacyActiveFilters NVARCHAR(MAX) =
        CASE WHEN ISJSON(@ActiveFilters) = 1 THEN @ActiveFilters ELSE '[]' END;
    DECLARE @LegacyFilterValues NVARCHAR(MAX) =
        CASE WHEN ISJSON(@FilterValues) = 1 THEN @FilterValues ELSE '{}' END;

    DECLARE @PreferencesJson NVARCHAR(MAX) =
        '{"schemaVersion":1,"columns":' + ISNULL(@ColumnsJson, '[]')
        + ',"sorting":' + @SortingJson
        + ',"density":"comfortable","pageSize":' + CAST(ISNULL(@PageSize, 10) AS NVARCHAR(20))
        + ',"legacy":{"activeFilters":' + @LegacyActiveFilters
        + ',"filterValues":' + @LegacyFilterValues + '}}';

    DECLARE @Now DATETIME = GETUTCDATE();

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @ExistingRevision INT = (
            SELECT Revision
            FROM dbo.UserTablePreferences WITH (UPDLOCK, HOLDLOCK)
            WHERE UserId = @UserId AND TableId = @TableId
        );

        IF @ExistingRevision IS NULL
        BEGIN
            INSERT INTO dbo.UserTablePreferences
                (UserId, TableId, PreferencesJson, SchemaVersion, Revision, CreatedAt, UpdatedAt)
            VALUES
                (@UserId, @TableId, @PreferencesJson, 1, 1, @Now, @Now);

            INSERT INTO dbo.UserTablePreferencesHistory
                (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
            VALUES
                (@UserId, @TableId, @PreferencesJson, 1, 1, 'INSERT', @Now);

            COMMIT TRANSACTION;
            SELECT 'INSERT' AS ChangeType, @Now AS ChangedAt;
            RETURN;
        END

        DECLARE @NewRevision INT = @ExistingRevision + 1;

        UPDATE dbo.UserTablePreferences
        SET PreferencesJson = @PreferencesJson,
            SchemaVersion = 1,
            Revision = @NewRevision,
            UpdatedAt = @Now
        WHERE UserId = @UserId AND TableId = @TableId;

        INSERT INTO dbo.UserTablePreferencesHistory
            (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
        VALUES
            (@UserId, @TableId, @PreferencesJson, 1, @NewRevision, 'UPDATE', @Now);

        COMMIT TRANSACTION;
        SELECT 'UPDATE' AS ChangeType, @Now AS ChangedAt;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;
        THROW;
    END CATCH
END
GO
