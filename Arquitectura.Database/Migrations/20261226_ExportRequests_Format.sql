-- Additive, idempotent migration: every legacy request remains a CSV request.
IF COL_LENGTH('dbo.ExportRequests', 'Format') IS NULL
    ALTER TABLE dbo.ExportRequests ADD [Format] NVARCHAR(4) NOT NULL
        CONSTRAINT DF_ExportRequests_Format DEFAULT(N'csv'),
        CONSTRAINT CK_ExportRequests_Format
            CHECK ([Format] COLLATE Latin1_General_100_BIN2 IN (N'csv', N'xlsx'));
GO
