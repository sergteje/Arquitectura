SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'ArquitecturaPartitionLab'
    THROW 51008, 'Wrong database.', 1;
-- Every query uses the same text and indexes on the two variants; only table name differs.
-- @company=1 heavy, 5 light; 2025 is an interior fiscal-year partition.
DECLARE @Cases table (Id int PRIMARY KEY, Label nvarchar(40), Query nvarchar(max));
INSERT @Cases VALUES
(1, N'heavy-company-year', N'SELECT COUNT_BIG(*) AS [Rows], SUM(Amount) AS Amount FROM {TABLE} WHERE OrganizationId=1 AND FiscalYear=2025'),
(2, N'light-company-year', N'SELECT COUNT_BIG(*) AS [Rows], SUM(Amount) AS Amount FROM {TABLE} WHERE OrganizationId=5 AND FiscalYear=2025'),
(3, N'year-only', N'SELECT COUNT_BIG(*) AS [Rows], SUM(Amount) AS Amount FROM {TABLE} WHERE FiscalYear=2025'),
(4, N'company-only', N'SELECT COUNT_BIG(*) AS [Rows], SUM(Amount) AS Amount FROM {TABLE} WHERE OrganizationId=1'),
(5, N'year-range-group', N'SELECT FiscalYear, State, COUNT_BIG(*) AS [Rows], SUM(Amount) AS Amount FROM {TABLE} WHERE FiscalYear BETWEEN 2023 AND 2025 GROUP BY FiscalYear, State ORDER BY FiscalYear, State'),
(6, N'keyset-page', N'SELECT TOP (100) Id, DocumentDate, State, Amount FROM {TABLE} WHERE OrganizationId=1 AND FiscalYear=2025 AND (DocumentDate>CONVERT(date,''2025-01-15'') OR (DocumentDate=CONVERT(date,''2025-01-15'') AND Id>5000)) ORDER BY DocumentDate, Id');
CREATE TABLE #Measurements (Scenario nvarchar(40), Variant varchar(11), Iteration int, ElapsedUs bigint);
DECLARE @case int=1, @iteration int, @first int, @which int, @label nvarchar(40), @template nvarchar(max), @sql nvarchar(max), @table sysname, @start datetime2(7);
WHILE @case <= 6
BEGIN
    SELECT @label=Label, @template=Query FROM @Cases WHERE Id=@case;
    DECLARE @comparison nvarchar(max) = REPLACE(@template, N' ORDER BY FiscalYear, State', N'');
    DECLARE @a nvarchar(max) = REPLACE(@comparison, N'{TABLE}', N'dbo.Baseline');
    DECLARE @b nvarchar(max) = REPLACE(@comparison, N'{TABLE}', N'dbo.Partitioned');
    DECLARE @verify nvarchar(max) = N'IF EXISTS (SELECT * FROM (' + @a + N') AS a EXCEPT SELECT * FROM (' + @b + N') AS b)
        OR EXISTS (SELECT * FROM (' + @b + N') AS b EXCEPT SELECT * FROM (' + @a + N') AS a)
        THROW 51009, ''Benchmark result mismatch.'', 1;';
    EXEC sys.sp_executesql @verify;
    PRINT CONCAT('QUERY_EQUALITY|', @label);
    SET @iteration=0;
    WHILE @iteration <= 10
    BEGIN
        SET @first=CASE WHEN @iteration%2=0 THEN 0 ELSE 1 END;
        SET @which=0;
        WHILE @which<2
        BEGIN
            SET @table=CASE WHEN (@first+@which)%2=0 THEN N'Baseline' ELSE N'Partitioned' END;
            SET @sql=REPLACE(@template, N'{TABLE}', N'dbo.' + QUOTENAME(@table)) + N' OPTION (MAXDOP 2);';
            PRINT CONCAT('MEASURE|', @label, '|', @table, '|', @iteration);
            -- Warmup round 0 excluded from timing summary; one actual plan for each variant/query.
            IF @iteration=0 SET STATISTICS XML ON;
            SET STATISTICS IO ON;
            SET STATISTICS TIME ON;
            SET @start=SYSUTCDATETIME();
            EXEC sys.sp_executesql @sql;
            DECLARE @elapsed bigint=DATEDIFF_BIG(microsecond,@start,SYSUTCDATETIME());
            SET STATISTICS TIME OFF;
            SET STATISTICS IO OFF;
            IF @iteration=0 SET STATISTICS XML OFF;
            IF @iteration>0 INSERT #Measurements VALUES (@label, @table, @iteration, @elapsed);
            SET @which+=1;
        END;
        SET @iteration+=1;
    END;
    SET @case+=1;
END;
-- Scoped write selectivity: update the same fixed 400 rows and roll back every round.
SET @label=N'scoped-update-rollback';
DECLARE @affected int, @writeSql nvarchar(max);
SET @iteration=0;
WHILE @iteration<=10
BEGIN
    SET @first=CASE WHEN @iteration%2=0 THEN 0 ELSE 1 END;
    SET @which=0;
    WHILE @which<2
    BEGIN
        SET @table=CASE WHEN (@first+@which)%2=0 THEN N'Baseline' ELSE N'Partitioned' END;
        SET @writeSql=N'UPDATE dbo.'+QUOTENAME(@table)+N' SET Amount=Amount+1 WHERE OrganizationId=1 AND FiscalYear=2025 AND Id<=10000 OPTION (MAXDOP 2); SET @affected=@@ROWCOUNT;';
        PRINT CONCAT('MEASURE|', @label, '|', @table, '|', @iteration);
        IF @iteration=0 SET STATISTICS XML ON;
        SET STATISTICS IO ON;
        SET STATISTICS TIME ON;
        SET @start=SYSUTCDATETIME();
        BEGIN TRAN;
        EXEC sys.sp_executesql @writeSql, N'@affected int OUTPUT', @affected=@affected OUTPUT;
        ROLLBACK TRAN;
        SET @elapsed=DATEDIFF_BIG(microsecond,@start,SYSUTCDATETIME());
        SET STATISTICS TIME OFF;
        SET STATISTICS IO OFF;
        IF @iteration=0 SET STATISTICS XML OFF;
        IF @affected<>400 THROW 51010, 'Scoped update affected unexpected rows.', 1;
        IF @iteration>0 INSERT #Measurements VALUES (@label, @table, @iteration, @elapsed);
        SET @which+=1;
    END;
    SET @iteration+=1;
END;
PRINT 'WRITE_EQUALITY|400 scoped rows per update; every transaction rolled back';
SELECT DISTINCT Scenario, Variant,
    COUNT(*) OVER (PARTITION BY Scenario,Variant) AS Samples,
    CONVERT(decimal(18,1),PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY ElapsedUs)
        OVER (PARTITION BY Scenario,Variant)) / 1000.0 AS P50Ms,
    CONVERT(decimal(18,1),PERCENTILE_CONT(0.95) WITHIN GROUP (ORDER BY ElapsedUs)
        OVER (PARTITION BY Scenario,Variant)) / 1000.0 AS P95Ms
FROM #Measurements ORDER BY Scenario, Variant;
SELECT Scenario,Variant,Iteration,ElapsedUs FROM #Measurements ORDER BY Scenario,Variant,Iteration;
GO
