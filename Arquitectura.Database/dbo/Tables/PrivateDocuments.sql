CREATE TABLE dbo.PrivateDocuments (
    Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PrivateDocuments PRIMARY KEY,
    StorageScope UNIQUEIDENTIFIER NOT NULL,
    OrganizationId BIGINT NOT NULL,
    OwnerUserId INT NOT NULL,
    SourceRequestId BIGINT NULL,
    SourceVersion BINARY(8) NULL,
    FileName NVARCHAR(120) NOT NULL,
    ContentType VARCHAR(100) NOT NULL,
    State TINYINT NOT NULL,
    SizeBytes BIGINT NULL,
    Sha256 BINARY(32) NULL,
    CreatedAt DATETIMEOFFSET(7) NOT NULL,
    ExpiresAt DATETIMEOFFSET(7) NOT NULL,
    CleanupAttemptAt DATETIMEOFFSET(7) NULL,
    CONSTRAINT FK_PrivateDocuments_Membership FOREIGN KEY (OrganizationId, OwnerUserId)
        REFERENCES dbo.OrganizationMemberships(OrganizationId, UserId),
    CONSTRAINT FK_PrivateDocuments_SourceRequest FOREIGN KEY (OrganizationId, SourceRequestId)
        REFERENCES dbo.LabRequests(OrganizationId, RequestId),
    CONSTRAINT CK_PrivateDocuments_Source CHECK ((SourceRequestId IS NULL AND SourceVersion IS NULL)
        OR (SourceRequestId IS NOT NULL AND SourceVersion IS NOT NULL)),
    CONSTRAINT CK_PrivateDocuments_State CHECK (State IN (0,1,2)),
    CONSTRAINT CK_PrivateDocuments_Metadata CHECK (
        (State IN (0,2) AND SizeBytes IS NULL AND Sha256 IS NULL)
        OR (State IN (1,2) AND SizeBytes IS NOT NULL AND SizeBytes BETWEEN 1 AND 10485760 AND Sha256 IS NOT NULL)),
    CONSTRAINT CK_PrivateDocuments_ContentType CHECK (
        ContentType IN ('application/pdf','text/csv','application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')),
    CONSTRAINT CK_PrivateDocuments_Expiry CHECK (ExpiresAt > CreatedAt)
);
GO
CREATE NONCLUSTERED INDEX IX_PrivateDocuments_OrganizationOwner
    ON dbo.PrivateDocuments(OrganizationId, OwnerUserId, State);
GO
CREATE NONCLUSTERED INDEX IX_PrivateDocuments_Cleanup
    ON dbo.PrivateDocuments(StorageScope, State, ExpiresAt, CleanupAttemptAt);
