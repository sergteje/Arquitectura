-- Assert the exact declaratively deployed Weather index (fresh/upgrade/idempotent publish).
SET NOCOUNT ON;
DECLARE @ObjectId int=OBJECT_ID(N'dbo.WeatherForecasts'), @IndexId int;
SELECT @IndexId=index_id FROM sys.indexes
WHERE object_id=@ObjectId AND name=N'IX_WeatherForecasts_TemperatureC_Id'
  AND type=2 AND is_unique=0 AND is_primary_key=0 AND is_disabled=0 AND is_hypothetical=0 AND has_filter=0;
IF @IndexId IS NULL
   OR (SELECT COUNT(*) FROM sys.index_columns WHERE object_id=@ObjectId AND index_id=@IndexId)<>2
   OR NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
                  WHERE ic.object_id=@ObjectId AND ic.index_id=@IndexId AND ic.key_ordinal=1 AND ic.is_descending_key=0 AND ic.is_included_column=0 AND c.name=N'TemperatureC')
   OR NOT EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
                  WHERE ic.object_id=@ObjectId AND ic.index_id=@IndexId AND ic.key_ordinal=2 AND ic.is_descending_key=0 AND ic.is_included_column=0 AND c.name=N'Id')
   THROW 51000,'Weather narrow index shape differs from expected keys or contains additional columns.',1;
PRINT 'Weather narrow index shape verified (TemperatureC ASC, Id ASC; no INCLUDE).';
GO
