-- =============================================
-- Seed: DataTable Metadatos
-- Inserta metadatos de WeatherForecasts
-- =============================================

SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM dbo.TableDefinitions WITH (UPDLOCK, HOLDLOCK) WHERE TableKey = 'WeatherForecasts')
BEGIN
-- WeatherForecasts
INSERT INTO dbo.TableDefinitions
    (TableKey, DisplayName, Description, DefaultPageSize, MaxPageSize, DefaultDensity, DefinitionVersion,
     AllowGlobalSearch, AllowColumnReorder, AllowColumnResize, AllowColumnVisibility, AllowColumnPinning,
     AllowSelection, AllowExport, IsActive)
VALUES
    ('WeatherForecasts', N'Pronósticos del tiempo', N'Pronósticos registrados', 20, 100, 'comfortable', 3,
     1, 1, 1, 1, 1, 1, 1, 1);

DECLARE @WFTableId INT = (SELECT SCOPE_IDENTITY());

INSERT INTO dbo.TableColumns
    (TableId, ColumnKey, DisplayName, DataType, Renderer, IsSortable, IsFilterable, IsVisibleByDefault,
     IsFilterVisibleByDefault, IsAlwaysVisible, IsSearchable, SortOrder, Width, MinWidth, MaxWidth, Alignment,
     FilterType, MetadataJson)
VALUES
    (@WFTableId, 'Id', 'ID', 'integer', 'number', 1, 1, 0, 0, 1, 0, 1, 80, 60, 120, 'right', NULL, N'{"selectedExportKey":true}'),
    (@WFTableId, 'Date', 'Fecha', 'date', 'date', 1, 1, 1, 1, 0, 0, 2, 130, 100, 200, 'left', 'daterange', NULL),
    (@WFTableId, 'TemperatureC', N'Temperatura (°C)', 'number', 'number', 1, 1, 1, 1, 0, 0, 3, 140, 100, 220, 'right', NULL, N'{"aggregate":"avg"}'),
    (@WFTableId, 'Summary', 'Resumen', 'string', 'text', 1, 1, 1, 1, 0, 1, 4, 220, 140, 400, 'left', 'select', N'{"options":[{"value":"Freezing","label":"Helado"},{"value":"Bracing","label":"Muy frío"},{"value":"Chilly","label":"Frío"},{"value":"Cool","label":"Fresco"},{"value":"Mild","label":"Suave"},{"value":"Warm","label":"Templado"},{"value":"Balmy","label":"Cálido"},{"value":"Hot","label":"Caluroso"},{"value":"Sweltering","label":"Sofocante"},{"value":"Scorching","label":"Calor extremo"}]}'),
    (@WFTableId, 'CreatedAt', 'Creado', 'datetime', 'datetime', 1, 1, 0, 0, 0, 0, 5, 160, 120, 260, 'left', 'daterange', NULL),
    (@WFTableId, 'UpdatedAt', 'Actualizado', 'datetime', 'datetime', 1, 0, 0, 0, 0, 0, 6, 160, 120, 260, 'left', NULL, NULL),
    (@WFTableId, 'CreatedBy', 'Creado por', 'string', 'text', 1, 0, 0, 0, 0, 0, 7, 160, 100, 260, 'left', NULL, NULL),
    (@WFTableId, 'UpdatedBy', 'Actualizado por', 'string', 'text', 1, 0, 0, 0, 0, 0, 8, 160, 100, 260, 'left', NULL, NULL);

-- Only an explicitly opted-in unique key can serve selected-row export.
UPDATE dbo.TableColumns
SET AllowedOperatorsJson = N'["equals","in"]'
WHERE TableId = @WFTableId AND ColumnKey = N'Id';

PRINT 'Seed completado: WeatherForecasts';
END;
COMMIT TRANSACTION;
GO
