-- Opt in the known unique WeatherForecasts identity, without relaxing other definitions.
-- Existing custom metadata and operators are preserved. Run before the selected-export frontend.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @changed TABLE (TableId INT);
UPDATE tc
SET IsFilterable = 1,
    AllowedOperatorsJson = CASE
        WHEN tc.AllowedOperatorsJson IS NULL THEN N'["equals","in"]'
        WHEN NOT EXISTS (SELECT 1 FROM OPENJSON(tc.AllowedOperatorsJson) op WHERE LOWER(op.[value]) = N'in')
            THEN JSON_MODIFY(tc.AllowedOperatorsJson, 'append $', N'in')
        ELSE tc.AllowedOperatorsJson END,
    MetadataJson = JSON_MODIFY(ISNULL(tc.MetadataJson, N'{}'), '$.selectedExportKey', CAST(1 AS BIT))
OUTPUT INSERTED.TableId INTO @changed
FROM dbo.TableColumns AS tc
INNER JOIN dbo.TableDefinitions AS td ON td.Id = tc.TableId
WHERE td.TableKey = N'WeatherForecasts'
  AND tc.ColumnKey = N'Id'
  AND tc.DataType = N'integer'
  AND (tc.MetadataJson IS NULL OR ISJSON(tc.MetadataJson, OBJECT) = 1)
  AND (tc.AllowedOperatorsJson IS NULL OR ISJSON(tc.AllowedOperatorsJson, ARRAY) = 1)
  AND (tc.IsFilterable = 0
       OR ISNULL(JSON_VALUE(tc.MetadataJson, '$.selectedExportKey'), N'false') <> N'true'
       OR NOT EXISTS (SELECT 1 FROM OPENJSON(tc.AllowedOperatorsJson) op WHERE LOWER(op.[value]) = N'in'));

-- Version the definition so previously cached column capabilities are reconciled.
UPDATE dbo.TableDefinitions
SET DefinitionVersion = DefinitionVersion + 1
WHERE Id IN (SELECT TableId FROM @changed);

COMMIT TRANSACTION;
GO
