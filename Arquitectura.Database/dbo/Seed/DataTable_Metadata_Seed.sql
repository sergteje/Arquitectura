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

-- Neutral laboratory requests: the scoped provider alone authorizes this definition and its Notes column.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM dbo.TableDefinitions WITH (UPDLOCK,HOLDLOCK) WHERE TableKey=N'LabRequests')
BEGIN
    INSERT dbo.TableDefinitions
        (TableKey,DisplayName,Description,DefaultPageSize,MaxPageSize,DefaultDensity,DefinitionVersion,
         AllowGlobalSearch,AllowColumnReorder,AllowColumnResize,AllowColumnVisibility,AllowColumnPinning,AllowSelection,AllowExport,IsActive)
    VALUES(N'LabRequests',N'Solicitudes de laboratorio',N'Solicitudes ficticias de la organización',20,100,'comfortable',1,1,1,1,1,1,1,1,1);

    DECLARE @LabTableId INT=CONVERT(INT,SCOPE_IDENTITY());
    INSERT dbo.TableColumns
        (TableId,ColumnKey,DisplayName,DataType,Renderer,IsSortable,IsFilterable,IsVisibleByDefault,
         IsFilterVisibleByDefault,IsAlwaysVisible,IsSearchable,SortOrder,Width,MinWidth,MaxWidth,Alignment,
         FilterType,AllowedOperatorsJson,MetadataJson)
    VALUES
        (@LabTableId,N'Id',N'ID',N'string',N'text',1,1,0,0,1,0,1,140,100,220,N'left',NULL,N'["equals","in"]',N'{"selectedExportKey":true,"selectedExportIdentity":"int64String"}'),
        (@LabTableId,N'Subject',N'Asunto',N'string',N'text',1,1,1,1,0,1,2,250,140,400,N'left',NULL,NULL,NULL),
        (@LabTableId,N'Notes',N'Notas',N'string',N'text',1,1,0,0,0,1,3,300,150,500,N'left',NULL,NULL,NULL),
        (@LabTableId,N'State',N'Estado',N'status',N'text',1,1,1,1,0,0,4,125,90,200,N'left',N'select',NULL,N'{"options":[{"value":"draft","label":"Borrador"},{"value":"submitted","label":"Enviada"},{"value":"approved","label":"Aprobada"},{"value":"rejected","label":"Rechazada"},{"value":"executed","label":"Ejecutada"}]}'),
        (@LabTableId,N'LineCount',N'Líneas',N'integer',N'number',1,1,1,0,0,0,5,100,80,150,N'right',NULL,NULL,N'{"aggregate":"sum"}'),
        (@LabTableId,N'CreatedAt',N'Creado',N'datetime',N'datetime',1,1,1,0,0,0,6,170,130,260,N'left',N'daterange',NULL,NULL),
        (@LabTableId,N'UpdatedAt',N'Actualizado',N'datetime',N'datetime',1,1,0,0,0,0,7,170,130,260,N'left',N'daterange',NULL,NULL);
END;
COMMIT TRANSACTION;
GO
