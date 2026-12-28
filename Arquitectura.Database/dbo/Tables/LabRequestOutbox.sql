CREATE TABLE dbo.LabRequestOutbox (
    EventId UNIQUEIDENTIFIER NOT NULL,
    RecipientUserId INT NOT NULL,
    State VARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    AttemptCount INT NOT NULL,
    NextAttemptUtc DATETIME2(7) NOT NULL,
    LeaseId UNIQUEIDENTIFIER NULL,
    LeaseUntilUtc DATETIME2(7) NULL,
    CompletedAtUtc DATETIME2(7) NULL,
    LastErrorCode VARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    TraceParent VARCHAR(55) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_LabRequestOutbox PRIMARY KEY CLUSTERED(EventId),
    CONSTRAINT UQ_LabRequestOutbox_EventRecipient UNIQUE(EventId,RecipientUserId),
    CONSTRAINT FK_LabRequestOutbox_Audit FOREIGN KEY(EventId) REFERENCES dbo.LabRequestAudit(EventId),
    CONSTRAINT FK_LabRequestOutbox_Recipient FOREIGN KEY(RecipientUserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_LabRequestOutbox_Attempts CHECK(AttemptCount BETWEEN 0 AND 5),
    CONSTRAINT CK_LabRequestOutbox_Error CHECK(LastErrorCode IS NULL OR LastErrorCode IN ('OUTBOX_CONSUMER_FAILED','OUTBOX_ATTEMPTS_EXHAUSTED')),
    CONSTRAINT CK_LabRequestOutbox_State CHECK (
        (State='pending' AND LeaseId IS NULL AND LeaseUntilUtc IS NULL AND CompletedAtUtc IS NULL)
        OR (State='leased' AND LeaseId IS NOT NULL AND LeaseUntilUtc IS NOT NULL AND CompletedAtUtc IS NULL)
        OR (State IN ('completed','dead') AND LeaseId IS NULL AND LeaseUntilUtc IS NULL AND CompletedAtUtc IS NOT NULL)
    )
);
GO
CREATE NONCLUSTERED INDEX IX_LabRequestOutbox_Due ON dbo.LabRequestOutbox(State,NextAttemptUtc,LeaseUntilUtc,EventId) INCLUDE(AttemptCount);
