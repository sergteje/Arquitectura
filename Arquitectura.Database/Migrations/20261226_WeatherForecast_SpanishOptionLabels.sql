-- Translate only shipped English labels, keeping values, order and custom metadata intact.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @tableId INT, @columnId INT, @metadata NVARCHAR(MAX);
SELECT @tableId = td.Id, @columnId = tc.Id, @metadata = tc.MetadataJson
FROM dbo.TableDefinitions td
INNER JOIN dbo.TableColumns tc WITH (UPDLOCK, HOLDLOCK) ON tc.TableId = td.Id
WHERE td.TableKey = N'WeatherForecasts' AND tc.ColumnKey = N'Summary';

IF ISJSON(@metadata, OBJECT) = 1 AND ISJSON(JSON_QUERY(@metadata, '$.options'), ARRAY) = 1
BEGIN
    DECLARE @translations TABLE (Value NVARCHAR(32) PRIMARY KEY, Label NVARCHAR(64));
    INSERT INTO @translations VALUES
        (N'Freezing', N'Helado'),
        (N'Bracing', N'Muy frío'),
        (N'Chilly', N'Frío'),
        (N'Cool', N'Fresco'),
        (N'Mild', N'Suave'),
        (N'Warm', N'Templado'),
        (N'Balmy', N'Cálido'),
        (N'Hot', N'Caluroso'),
        (N'Sweltering', N'Sofocante'),
        (N'Scorching', N'Calor extremo');
    DECLARE @changes TABLE (Idx INT PRIMARY KEY, Label NVARCHAR(64));
    INSERT INTO @changes
    SELECT CONVERT(INT, item.[key]), tr.Label
    FROM OPENJSON(@metadata, '$.options') item
    INNER JOIN @translations tr ON tr.Value COLLATE Latin1_General_100_BIN2 = JSON_VALUE(CASE WHEN item.type = 5 THEN item.[value] ELSE N'{}' END, '$.value')
    WHERE JSON_VALUE(CASE WHEN item.type = 5 THEN item.[value] ELSE N'{}' END, '$.label') COLLATE Latin1_General_100_BIN2 = tr.Value;

    IF EXISTS (SELECT 1 FROM @changes)
    BEGIN
        DECLARE @index INT, @label NVARCHAR(64);
        WHILE EXISTS (SELECT 1 FROM @changes)
        BEGIN
            SELECT TOP (1) @index = Idx, @label = Label FROM @changes ORDER BY Idx;
            SET @metadata = JSON_MODIFY(@metadata, CONCAT('$.options[', @index, '].label'), @label);
            DELETE FROM @changes WHERE Idx = @index;
        END;
        UPDATE dbo.TableColumns SET MetadataJson = @metadata WHERE Id = @columnId;
        UPDATE dbo.TableDefinitions SET DefinitionVersion = DefinitionVersion + 1 WHERE Id = @tableId;
    END;
END;
COMMIT TRANSACTION;
GO
