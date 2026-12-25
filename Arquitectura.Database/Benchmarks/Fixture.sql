-- Only for disposable CI databases. Refuse to alter a nonempty dataset.
SET NOCOUNT ON;
IF EXISTS (SELECT 1 FROM dbo.WeatherForecasts)
    THROW 51000, 'Benchmark requires an empty disposable WeatherForecasts table.', 1;
;WITH numbers AS (
    SELECT TOP ($(Rows)) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects a CROSS JOIN sys.all_objects b
)
INSERT dbo.WeatherForecasts ([Date], TemperatureC, Summary)
SELECT DATEADD(DAY, CONVERT(INT, n % 365), CONVERT(DATETIME, '20200101', 112)),
    CONVERT(INT, n % 25), CASE WHEN n % 100 = 0 THEN NULL ELSE CONCAT(N'group-', n % 10000) END
FROM numbers;
GO
