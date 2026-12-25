-- Additive, idempotent migration for already deployed databases.
IF COL_LENGTH('dbo.ExportRequests', 'ExecutionId') IS NULL
    ALTER TABLE dbo.ExportRequests ADD ExecutionId UNIQUEIDENTIFIER NULL;
IF COL_LENGTH('dbo.ExportRequests', 'LeaseUntil') IS NULL
    ALTER TABLE dbo.ExportRequests ADD LeaseUntil DATETIME2 NULL;
IF COL_LENGTH('dbo.ExportRequests', 'DispatchAfter') IS NULL
    ALTER TABLE dbo.ExportRequests ADD DispatchAfter DATETIME2 NULL;
IF COL_LENGTH('dbo.ExportRequests', 'Attempts') IS NULL
    ALTER TABLE dbo.ExportRequests ADD Attempts INT NOT NULL
        CONSTRAINT DF_ExportRequests_Attempts DEFAULT(0);
GO
