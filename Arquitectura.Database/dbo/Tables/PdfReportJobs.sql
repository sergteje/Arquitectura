CREATE TABLE dbo.PdfReportJobs (
    Id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_PdfReportJobs PRIMARY KEY,
    StorageScope UNIQUEIDENTIFIER NOT NULL,
    OrganizationId BIGINT NOT NULL,
    OwnerUserId INT NOT NULL,
    RequestId BIGINT NOT NULL,
    SourceVersion BINARY(8) NOT NULL,
    Locale VARCHAR(5) NOT NULL,
    State VARCHAR(16) NOT NULL,
    AttemptCount INT NOT NULL,
    DispatchAfter DATETIMEOFFSET(7) NOT NULL,
    LeaseUntil DATETIMEOFFSET(7) NULL,
    ExecutionId UNIQUEIDENTIFIER NULL,
    DocumentId UNIQUEIDENTIFIER NULL,
    ErrorCode VARCHAR(64) NULL,
    TraceParent VARCHAR(55) COLLATE Latin1_General_100_BIN2 NULL,
    CreatedAt DATETIMEOFFSET(7) NOT NULL,
    ExpiresAt DATETIMEOFFSET(7) NOT NULL,
    CONSTRAINT FK_PdfReportJobs_Membership FOREIGN KEY (OrganizationId, OwnerUserId)
        REFERENCES dbo.OrganizationMemberships(OrganizationId, UserId),
    CONSTRAINT FK_PdfReportJobs_Request FOREIGN KEY (OrganizationId, RequestId)
        REFERENCES dbo.LabRequests(OrganizationId, RequestId),
    CONSTRAINT CK_PdfReportJobs_Locale CHECK (Locale IN ('es-ES','en-US')),
    CONSTRAINT CK_PdfReportJobs_State CHECK (State IN ('Pending','Running','Completed','Failed','Cancelled')),
    CONSTRAINT CK_PdfReportJobs_Attempts CHECK (AttemptCount BETWEEN 0 AND 3),
    CONSTRAINT CK_PdfReportJobs_Lease CHECK (
        (State='Running' AND LeaseUntil IS NOT NULL AND ExecutionId IS NOT NULL AND DocumentId IS NOT NULL)
        OR (State<>'Running' AND LeaseUntil IS NULL AND ExecutionId IS NULL)),
    CONSTRAINT CK_PdfReportJobs_Completed CHECK (State<>'Completed' OR DocumentId IS NOT NULL),
    CONSTRAINT CK_PdfReportJobs_Expiry CHECK (ExpiresAt > CreatedAt)
);
GO
CREATE NONCLUSTERED INDEX IX_PdfReportJobs_Dispatch ON dbo.PdfReportJobs(StorageScope,State,DispatchAfter,ExpiresAt);
GO
CREATE NONCLUSTERED INDEX IX_PdfReportJobs_Quota ON dbo.PdfReportJobs(OrganizationId,OwnerUserId,State,ExpiresAt);
