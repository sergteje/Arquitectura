-- =============================================
-- Seed: DataTable Metadatos
-- Inserta metadatos de WeatherForecasts
-- =============================================

-- WeatherForecasts
INSERT INTO dbo.TableDefinitions (TableKey, DisplayName, DefaultPageSize)
VALUES ('WeatherForecasts', 'Pronósticos del tiempo', 10);

DECLARE @WFTableId INT = (SELECT SCOPE_IDENTITY());

INSERT INTO dbo.TableColumns (TableId, ColumnKey, DisplayName, DataType, IsSortable, IsFilterable, IsVisibleByDefault, IsFilterVisibleByDefault, IsAlwaysVisible, SortOrder, FilterType)
VALUES 
    (@WFTableId, 'Id', 'ID', 'number', 1, 0, 0, 0, 1, 1, NULL),
    (@WFTableId, 'Date', 'Fecha', 'date', 1, 1, 1, 1, 0, 2, 'daterange'),
    (@WFTableId, 'TemperatureC', 'Temperatura (°C)', 'number', 1, 1, 1, 1, 0, 3, NULL),
    (@WFTableId, 'Summary', 'Resumen', 'string', 1, 1, 1, 1, 0, 4, 'select'),
    (@WFTableId, 'CreatedAt', 'Creado', 'date', 1, 1, 0, 0, 0, 5, 'daterange'),
    (@WFTableId, 'UpdatedAt', 'Actualizado', 'date', 1, 0, 0, 0, 0, 6, NULL),
    (@WFTableId, 'CreatedBy', 'Creado por', 'string', 1, 0, 0, 0, 0, 7, NULL),
    (@WFTableId, 'UpdatedBy', 'Actualizado por', 'string', 1, 0, 0, 0, 0, 8, NULL);

PRINT 'Seed completado: WeatherForecasts';
GO