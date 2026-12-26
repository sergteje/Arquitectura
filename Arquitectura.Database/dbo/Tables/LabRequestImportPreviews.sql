CREATE TABLE dbo.LabRequestImportPreviews (
    PreviewId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_LabRequestImportPreviews PRIMARY KEY,
    OrganizationId BIGINT NOT NULL,
    OwnerUserId INT NOT NULL,
    SourceSha256 BINARY(32) NOT NULL,
    SnapshotJson NVARCHAR(MAX) NOT NULL,
    DataRowCount INT NOT NULL,
    HasErrors BIT NOT NULL,
    CreatedAt DATETIMEOFFSET(7) NOT NULL,
    ExpiresAt DATETIMEOFFSET(7) NOT NULL,
    CommittedAt DATETIMEOFFSET(7) NULL,
    CommittedCount INT NULL,
    -- One preview per private source. Existing document quotas/cleanup bound staging and receipts.
    CONSTRAINT FK_LabRequestImportPreviews_Document FOREIGN KEY (PreviewId)
        REFERENCES dbo.PrivateDocuments(Id) ON DELETE CASCADE,
    CONSTRAINT CK_LabRequestImportPreviews_Snapshot CHECK (
        ISJSON(SnapshotJson, ARRAY)=1 AND DATALENGTH(SnapshotJson)<=12582912 AND DataRowCount BETWEEN 1 AND 500),
    CONSTRAINT CK_LabRequestImportPreviews_Expiry CHECK (ExpiresAt > CreatedAt),
    CONSTRAINT CK_LabRequestImportPreviews_Receipt CHECK (
        (CommittedAt IS NULL AND CommittedCount IS NULL)
        OR (CommittedAt IS NOT NULL AND CommittedCount IS NOT NULL AND CommittedCount=DataRowCount
            AND HasErrors=0 AND CommittedAt >= CreatedAt AND CommittedAt < ExpiresAt))
);
