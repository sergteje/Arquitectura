-- Only executed against the local, disposable CI database. Never alters a nonempty dataset.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Rows bigint = TRY_CONVERT(bigint, '$(Rows)');
IF DB_NAME() <> N'Arquitectura' OR @Rows IS NULL OR @Rows NOT IN (100000,1000000,10000000) OR EXISTS (SELECT 1 FROM dbo.WeatherForecasts)
    THROW 51000, 'Scale fixture requires empty disposable Arquitectura and an allowlisted row count.', 1;
-- Keep log reuse bounded on the disposable database. Do not reset the identity or delete existing data.
ALTER DATABASE [Arquitectura] SET RECOVERY SIMPLE;
DECLARE @FileName sysname, @FileType tinyint, @Cap int, @Sql nvarchar(max);
DECLARE files CURSOR LOCAL FAST_FORWARD FOR SELECT name, type FROM sys.database_files WHERE type IN (0,1);
OPEN files;
FETCH NEXT FROM files INTO @FileName,@FileType;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @Cap=CASE WHEN @FileType=0 THEN 6144 ELSE 2048 END;
    SET @Sql=N'ALTER DATABASE [Arquitectura] MODIFY FILE (NAME='+QUOTENAME(@FileName)+N',MAXSIZE='+CONVERT(nvarchar(10),@Cap)+N'MB)';
    EXEC sys.sp_executesql @Sql;
    FETCH NEXT FROM files INTO @FileName,@FileType;
END;
CLOSE files;
DEALLOCATE files;
-- Exactly 100k deterministic numbers; independent of the catalog's cardinality.
CREATE TABLE #Numbers(n int NOT NULL PRIMARY KEY);
WITH d(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) v(n))
INSERT #Numbers(n)
SELECT a.n+10*b.n+100*c.n+1000*e.n+10000*f.n+1 FROM d a CROSS JOIN d b CROSS JOIN d c CROSS JOIN d e CROSS JOIN d f;
DECLARE @Offset bigint=0;
WHILE @Offset < @Rows
BEGIN
    INSERT dbo.WeatherForecasts ([Date],TemperatureC,Summary)
    SELECT DATEADD(DAY,CONVERT(int,(@Offset+n)%365),CONVERT(datetime,'20200101',112)),
           CONVERT(int,(@Offset+n)%25),
           CASE WHEN (@Offset+n)%100=0 THEN NULL ELSE CONCAT(N'group-',(@Offset+n)%10000) END
    FROM #Numbers;
    IF @@ROWCOUNT <> 100000 THROW 51000,'Incomplete scale fixture batch.',1;
    SET @Offset+=100000;
    CHECKPOINT;
END;
DECLARE @Actual bigint=(SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts);
DECLARE @Zero bigint=(SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts WHERE TemperatureC=0);
DECLARE @Nulls bigint=(SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts WHERE Summary IS NULL);
IF @Actual<>@Rows OR @Zero<>@Rows/25 OR @Nulls<>@Rows/100
    THROW 51000,'Scale fixture verification failed.',1;
SELECT @Rows AS expected_rows,@Actual AS actual_rows,@Zero AS zero_temperature_rows,@Nulls AS null_summary_rows;
GO
