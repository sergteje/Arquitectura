-- Only run inside a fresh, disposable SQL Server container (see run.sh).
USE master;
GO
SET NOCOUNT ON;
IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'ArquitecturaPartitionLab')
    THROW 51000, 'Partition lab requires a fresh SQL Server instance.', 1;
GO
CREATE DATABASE ArquitecturaPartitionLab
ON PRIMARY (NAME = 'PartitionLabData', FILENAME = '/var/opt/mssql/data/PartitionLab.mdf',
    SIZE = 128MB, MAXSIZE = 8192MB, FILEGROWTH = 128MB)
LOG ON (NAME = 'PartitionLabLog', FILENAME = '/var/opt/mssql/data/PartitionLab.ldf',
    SIZE = 128MB, MAXSIZE = 2048MB, FILEGROWTH = 128MB);
GO
ALTER DATABASE ArquitecturaPartitionLab SET RECOVERY SIMPLE;
GO
USE ArquitecturaPartitionLab;
GO
CREATE PARTITION FUNCTION pf_FiscalYear (int)
AS RANGE RIGHT FOR VALUES (2020, 2021, 2022, 2023, 2024, 2025, 2026, 2027, 2028, 2029, 2030);
CREATE PARTITION SCHEME ps_FiscalYear AS PARTITION pf_FiscalYear ALL TO ([PRIMARY]);

CREATE TABLE dbo.Baseline (
    FiscalYear int NOT NULL,
    OrganizationId int NOT NULL,
    Id bigint NOT NULL,
    DocumentDate date NOT NULL,
    State tinyint NOT NULL,
    Amount decimal(12,2) NOT NULL,
    CONSTRAINT PK_Baseline PRIMARY KEY CLUSTERED (FiscalYear, OrganizationId, Id)
) ON [PRIMARY];

CREATE TABLE dbo.Partitioned (
    FiscalYear int NOT NULL,
    OrganizationId int NOT NULL,
    Id bigint NOT NULL,
    DocumentDate date NOT NULL,
    State tinyint NOT NULL,
    Amount decimal(12,2) NOT NULL,
    CONSTRAINT PK_Partitioned PRIMARY KEY CLUSTERED (FiscalYear, OrganizationId, Id)
        ON ps_FiscalYear(FiscalYear)
) ON ps_FiscalYear(FiscalYear);

CREATE INDEX IX_Baseline_CompanyYearDate ON dbo.Baseline (OrganizationId, FiscalYear, DocumentDate, Id)
    INCLUDE (State, Amount) ON [PRIMARY];
CREATE INDEX IX_Partitioned_CompanyYearDate ON dbo.Partitioned (OrganizationId, FiscalYear, DocumentDate, Id)
    INCLUDE (State, Amount) ON ps_FiscalYear(FiscalYear);
GO
SELECT @@VERSION AS SqlServerVersion;
SELECT name, value_in_use FROM sys.configurations WHERE name IN ('max server memory (MB)', 'max degree of parallelism');
GO
