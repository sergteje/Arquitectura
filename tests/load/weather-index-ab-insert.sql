-- Synthetic rollback-only write sample; never part of timed reads.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME()<>N'Arquitectura'
    THROW 51000,'Disposable database required.',1;
DECLARE @Start datetime2(7), @Elapsed bigint, @Inserted int, @LogBytes bigint;
BEGIN TRANSACTION;
SET @Start=SYSDATETIME();
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
WITH d(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) v(n)),
numbers(n) AS (SELECT a.n+10*b.n+100*c.n+1000*e.n+1 FROM d a CROSS JOIN d b CROSS JOIN d c CROSS JOIN d e)
INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary,CreatedAt,CreatedBy)
SELECT DATEADD(DAY,n%365,CONVERT(datetime,'20200101',112)),n%25,
       CASE WHEN n%100=0 THEN NULL ELSE CONCAT(N'write-sample-',n) END,
       CONVERT(datetime,'20200101',112),N'fixture'
FROM numbers;
SET @Inserted=@@ROWCOUNT;
SET @Elapsed=DATEDIFF_BIG(MICROSECOND,@Start,SYSDATETIME());
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
SELECT @LogBytes=t.database_transaction_log_bytes_used
FROM sys.dm_tran_database_transactions t JOIN sys.dm_tran_current_transaction curr ON curr.transaction_id=t.transaction_id
WHERE t.database_id=DB_ID();
IF @Inserted<>10000 OR @LogBytes IS NULL
    THROW 51000,'Incomplete insert sample.',1;
ROLLBACK TRANSACTION;
SELECT @Inserted AS inserted_rows,@Elapsed AS insert_elapsed_microseconds,@LogBytes AS transaction_log_bytes_used;
GO
