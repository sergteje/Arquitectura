-- A durable, idempotent local receiver. It does not send notifications or communicate externally.
CREATE TABLE dbo.LabRequestOutboxReceipts (
    EventId UNIQUEIDENTIFIER NOT NULL,
    RecordedAtUtc DATETIME2(7) NOT NULL,
    CONSTRAINT PK_LabRequestOutboxReceipts PRIMARY KEY CLUSTERED(EventId),
    CONSTRAINT FK_LabRequestOutboxReceipts_Event FOREIGN KEY(EventId) REFERENCES dbo.LabRequestOutbox(EventId)
);
