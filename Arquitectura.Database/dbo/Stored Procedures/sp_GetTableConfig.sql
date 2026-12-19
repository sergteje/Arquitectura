-- =============================================
-- sp_GetTableConfig
-- Obtiene configuración de tabla + preferencias de usuario
-- Compatibility projection over the versioned PreferencesJson document
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetTableConfig]
    @TableKey NVARCHAR(100),
    @UserId INT
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Obtener la definición de la tabla
    DECLARE @TableId INT;
    DECLARE @DefaultPageSize INT;

    SELECT @TableId = Id, @DefaultPageSize = ISNULL(DefaultPageSize, 10)
    FROM dbo.TableDefinitions
    WHERE TableKey = @TableKey;

    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    -- 2. Obtener todas las columnas activas de la tabla
    SELECT
        ColumnKey,
        DisplayName,
        DataType,
        IsSortable,
        IsFilterable,
        IsVisibleByDefault,
        IsFilterVisibleByDefault,
        IsAlwaysVisible,
        SortOrder,
        Width,
        FilterType
    FROM dbo.TableColumns
    WHERE TableId = @TableId AND IsActive = 1
    ORDER BY SortOrder;

    -- 3. Obtener preferencias del usuario proyectadas al contrato heredado (si existen)
    SELECT
        COALESCE(
            CAST(
                '[' + (
                    SELECT STRING_AGG(CAST('"' + STRING_ESCAPE(c.[key], 'json') + '"' AS NVARCHAR(MAX)), ',')
                        WITHIN GROUP (ORDER BY COALESCE(c.[order], 2147483647), c.[key])
                    FROM OPENJSON(p.PreferencesJson, '$.columns')
                        WITH ([key] NVARCHAR(100) '$.key', [visible] BIT '$.visible', [order] INT '$.order') AS c
                    WHERE c.[visible] = 1
                ) + ']'
            AS NVARCHAR(MAX)),
            '[]') AS VisibleColumns,
        COALESCE(JSON_QUERY(p.PreferencesJson, '$.legacy.activeFilters'), '[]') AS ActiveFilters,
        COALESCE(JSON_QUERY(p.PreferencesJson, '$.legacy.filterValues'), '{}') AS FilterValues,
        '{"column":' + ISNULL('"' + STRING_ESCAPE(JSON_VALUE(p.PreferencesJson, '$.sorting[0].id'), 'json') + '"', 'null')
            + ',"direction":"' + CASE WHEN LOWER(ISNULL(JSON_VALUE(p.PreferencesJson, '$.sorting[0].desc'), 'false')) IN ('true', '1') THEN 'desc' ELSE 'asc' END + '"}' AS SortConfig,
        COALESCE(TRY_CONVERT(INT, JSON_VALUE(p.PreferencesJson, '$.pageSize')), @DefaultPageSize) AS PageSize
    FROM dbo.UserTablePreferences AS p
    WHERE p.UserId = @UserId AND p.TableId = @TableId;

    -- 4. Devolver PageSize por defecto
    SELECT @DefaultPageSize AS DefaultPageSize;
END
GO
