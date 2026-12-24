-- Adds the configurable aggregate metadata for WeatherForecasts.TemperatureC on existing databases.
UPDATE tc
SET tc.MetadataJson = N'{"aggregate":"avg"}'
FROM dbo.TableColumns AS tc
INNER JOIN dbo.TableDefinitions AS td ON td.Id = tc.TableId
WHERE td.TableKey = N'WeatherForecasts'
  AND tc.ColumnKey = N'TemperatureC'
  AND tc.MetadataJson IS NULL;
GO
