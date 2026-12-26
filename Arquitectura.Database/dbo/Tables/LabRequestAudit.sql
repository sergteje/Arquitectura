CREATE TABLE dbo.LabRequestAudit (
    AuditId BIGINT IDENTITY (1,1) NOT NULL,
    EventId UNIQUEIDENTIFIER NOT NULL,
    OrganizationId BIGINT NOT NULL,
    RequestId BIGINT NOT NULL,
    ActorUserId INT NOT NULL,
    EntityType VARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ChangeType VARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    PreviousState VARCHAR(16) NULL,
    CurrentState VARCHAR(16) NOT NULL,
    PreviousVersion BINARY(8) NULL,
    CurrentVersion BINARY(8) NOT NULL,
    PreviousLineCount INT NOT NULL,
    CurrentLineCount INT NOT NULL,
    CorrelationId CHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OccurredAtUtc DATETIME2(7) NOT NULL,
    CONSTRAINT PK_LabRequestAudit PRIMARY KEY CLUSTERED(AuditId),
    CONSTRAINT UQ_LabRequestAudit_Event UNIQUE(EventId),
    CONSTRAINT UQ_LabRequestAudit_Organization_Request_Event UNIQUE(OrganizationId,RequestId,EventId),
    CONSTRAINT FK_LabRequestAudit_Request FOREIGN KEY(OrganizationId,RequestId) REFERENCES dbo.LabRequests(OrganizationId,RequestId),
    CONSTRAINT FK_LabRequestAudit_Actor FOREIGN KEY(ActorUserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_LabRequestAudit_Entity CHECK (EntityType='lab-request'),
    CONSTRAINT CK_LabRequestAudit_Change CHECK (ChangeType IN ('created','updated','submitted','approved','rejected','executed')),
    CONSTRAINT CK_LabRequestAudit_Counts CHECK (PreviousLineCount BETWEEN 0 AND 50 AND CurrentLineCount BETWEEN 1 AND 50),
    CONSTRAINT CK_LabRequestAudit_Correlation CHECK (LEN(CorrelationId)=32 AND CorrelationId NOT LIKE '%[^a-fA-F0-9]%')
);
GO
CREATE NONCLUSTERED INDEX IX_LabRequestAudit_Request ON dbo.LabRequestAudit(OrganizationId,RequestId,AuditId);
