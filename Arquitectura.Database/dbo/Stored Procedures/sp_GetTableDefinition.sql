-- =============================================
-- sp_GetTableDefinition
-- Returns one active grid definition and its active columns
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetTableDefinition]
    @TableKey NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        Id AS TableId,
        TableKey,
        DisplayName AS Title,
        Description,
        DefinitionVersion,
        DefaultPageSize,
        MaxPageSize,
        DefaultDensity,
        AllowGlobalSearch,
        AllowColumnReorder,
        AllowColumnResize,
        AllowColumnVisibility,
        AllowColumnPinning,
        AllowSelection,
        AllowExport,
        IsActive,
        UpdatedAt
    FROM dbo.TableDefinitions
    WHERE TableKey = @TableKey AND TableKey<>N'LabRequests' AND IsActive = 1;

    SELECT
        ColumnKey,
        DisplayName AS Title,
        Description,
        DataType,
        Renderer,
        Format,
        IsSortable,
        IsFilterable,
        IsVisibleByDefault,
        IsFilterVisibleByDefault,
        IsAlwaysVisible,
        IsSearchable,
        IsResizable,
        IsReorderable,
        IsPinnable,
        SortOrder,
        Width,
        MinWidth,
        MaxWidth,
        Alignment,
        FilterType,
        AllowedOperatorsJson,
        DefaultValue,
        MetadataJson,
        IsActive
    FROM dbo.TableColumns
    WHERE TableId = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey AND TableKey<>N'LabRequests' AND IsActive = 1)
      AND IsActive = 1
    ORDER BY SortOrder, ColumnKey;
END
GO
