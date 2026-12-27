SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'ArquitecturaPartitionLab'
    THROW 51001, 'Wrong database.', 1;
DECLARE @target int = $(Rows);
IF @target NOT IN (100000, 1000000, 10000000)
    THROW 51002, 'Unsupported row count.', 1;

-- Exactly 100,000 offsets, without relying on catalog cardinality.
CREATE TABLE #Numbers (N int NOT NULL PRIMARY KEY);
WITH d(N) AS (SELECT N FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS v(N))
INSERT #Numbers
SELECT a.N + 10*b.N + 100*c.N + 1000*e.N + 10000*f.N
FROM d a CROSS JOIN d b CROSS JOIN d c CROSS JOIN d e CROSS JOIN d f;
CREATE TABLE #Batch (
    FiscalYear int NOT NULL, OrganizationId int NOT NULL, Id bigint NOT NULL,
    DocumentDate date NOT NULL, State tinyint NOT NULL, Amount decimal(12,2) NOT NULL
);
DECLARE @baseline bigint = (SELECT COUNT_BIG(*) FROM dbo.Baseline),
    @partitioned bigint = (SELECT COUNT_BIG(*) FROM dbo.Partitioned);
IF @baseline <> @partitioned OR @baseline >= @target
    THROW 51003, 'Load stages must be strictly increasing and start in sync.', 1;
DECLARE @offset bigint = @baseline;
DECLARE @start datetime2(7), @aUs bigint = 0, @bUs bigint = 0;
WHILE @offset < @target
BEGIN
    TRUNCATE TABLE #Batch;
    INSERT #Batch (FiscalYear, OrganizationId, Id, DocumentDate, State, Amount)
    SELECT y.FiscalYear,
        CASE WHEN n.Seed % 100 < 40 THEN 1 ELSE 2 + ((n.Seed % 100 - 40) % 24) END,
        n.Seed + 1,
        DATEFROMPARTS(y.FiscalYear, 1 + (n.Seed / 1000) % 12, 1 + (n.Seed / 12000) % 28),
        (n.Seed / 10000) % 5,
        CONVERT(decimal(12,2), ((n.Seed * 37) % 1000000) / 100.0)
    FROM #Numbers AS batchNumber
    CROSS APPLY (VALUES (@offset + batchNumber.N)) AS n(Seed)
    CROSS APPLY (VALUES (CONVERT(int, 2020 + (n.Seed / 100) % 10))) AS y(FiscalYear)
    WHERE n.Seed < @target;
    -- Alternating insert order limits systematic first/second-table bias.
    IF (@offset / 100000) % 2 = 0
    BEGIN
        SET @start = SYSUTCDATETIME();
        INSERT dbo.Baseline SELECT * FROM #Batch;
        SET @aUs += DATEDIFF_BIG(microsecond, @start, SYSUTCDATETIME());
        SET @start = SYSUTCDATETIME();
        INSERT dbo.Partitioned SELECT * FROM #Batch;
        SET @bUs += DATEDIFF_BIG(microsecond, @start, SYSUTCDATETIME());
    END
    ELSE
    BEGIN
        SET @start = SYSUTCDATETIME();
        INSERT dbo.Partitioned SELECT * FROM #Batch;
        SET @bUs += DATEDIFF_BIG(microsecond, @start, SYSUTCDATETIME());
        SET @start = SYSUTCDATETIME();
        INSERT dbo.Baseline SELECT * FROM #Batch;
        SET @aUs += DATEDIFF_BIG(microsecond, @start, SYSUTCDATETIME());
    END;
    SET @offset += 100000;
    CHECKPOINT;
END;
UPDATE STATISTICS dbo.Baseline WITH FULLSCAN;
UPDATE STATISTICS dbo.Partitioned WITH FULLSCAN;

SELECT 'LOAD' AS Evidence, @target AS TargetRows, @baseline AS PreviousRows,
    @aUs AS BaselineInsertUs, @bUs AS PartitionedInsertUs;
SELECT 'COUNT' AS Evidence, 'Baseline' AS Variant, COUNT_BIG(*) AS ActualRows FROM dbo.Baseline
UNION ALL SELECT 'COUNT', 'Partitioned', COUNT_BIG(*) FROM dbo.Partitioned;
IF (SELECT COUNT_BIG(*) FROM dbo.Baseline) <> @target
    OR (SELECT COUNT_BIG(*) FROM dbo.Partitioned) <> @target
    THROW 51004, 'Row count mismatch.', 1;

-- Exact equality for all columns (unique keys mean no duplicate multiplicity loss).
IF EXISTS (SELECT FiscalYear, OrganizationId, Id, DocumentDate, State, Amount FROM dbo.Baseline
    EXCEPT SELECT FiscalYear, OrganizationId, Id, DocumentDate, State, Amount FROM dbo.Partitioned)
OR EXISTS (SELECT FiscalYear, OrganizationId, Id, DocumentDate, State, Amount FROM dbo.Partitioned
    EXCEPT SELECT FiscalYear, OrganizationId, Id, DocumentDate, State, Amount FROM dbo.Baseline)
    THROW 51005, 'Stored rows differ.', 1;
SELECT 'EXACT_EQUALITY' AS Evidence, @target AS VerifiedRows;

SELECT FiscalYear, OrganizationId, COUNT_BIG(*) AS ActualRows, SUM(Amount) AS TotalAmount
FROM dbo.Partitioned GROUP BY FiscalYear, OrganizationId ORDER BY FiscalYear, OrganizationId;
SELECT COUNT_BIG(*) AS CompanyYearPairs FROM
    (SELECT FiscalYear, OrganizationId FROM dbo.Partitioned GROUP BY FiscalYear, OrganizationId) AS pairs;
IF (SELECT COUNT_BIG(*) FROM dbo.Partitioned WHERE OrganizationId=1) <> @target * 4 / 10
    THROW 51006, 'Expected skew not present.', 1;
IF (SELECT COUNT(DISTINCT FiscalYear) FROM dbo.Partitioned) <> 10
    OR (SELECT COUNT(DISTINCT OrganizationId) FROM dbo.Partitioned) <> 25
    THROW 51007, 'Expected distribution not present.', 1;

SELECT OBJECT_NAME(p.object_id) AS Variant, i.name AS IndexName, p.partition_number,
    p.row_count, p.used_page_count * 8 AS UsedKiB, p.reserved_page_count * 8 AS ReservedKiB
FROM sys.dm_db_partition_stats p JOIN sys.indexes i
    ON i.object_id=p.object_id AND i.index_id=p.index_id
WHERE p.object_id IN (OBJECT_ID('dbo.Baseline'), OBJECT_ID('dbo.Partitioned'))
ORDER BY Variant, IndexName, p.partition_number;
-- Ten interior clustered-index partitions must contain the expected row count.
IF (SELECT COUNT(*) FROM sys.dm_db_partition_stats
    WHERE object_id=OBJECT_ID('dbo.Partitioned') AND index_id=1)<>12
OR EXISTS (
    SELECT 1 FROM sys.dm_db_partition_stats
    WHERE object_id=OBJECT_ID('dbo.Partitioned') AND index_id=1
    AND row_count<>CASE WHEN partition_number BETWEEN 2 AND 11 THEN @target/10 ELSE 0 END
)
    THROW 51011, 'Physical partition population differs from expected fiscal-year distribution.', 1;
SELECT name, size * 8 AS AllocatedKiB FROM sys.database_files;
GO
