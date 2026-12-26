-- A durable skip is a receiver effect too: a crash before ACK must not later deliver
-- a previously ineligible event simply because the recipient acquired a grant.
CREATE TABLE dbo.OrganizationNotificationReceipts (
    EventId UNIQUEIDENTIFIER NOT NULL,
    OrganizationId BIGINT NOT NULL,
    RequestId BIGINT NOT NULL,
    RecipientUserId INT NOT NULL,
    Outcome VARCHAR(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RecordedAtUtc DATETIME2(7) NOT NULL,
    CONSTRAINT PK_OrganizationNotificationReceipts PRIMARY KEY CLUSTERED(EventId),
    CONSTRAINT FK_OrganizationNotificationReceipts_EventRecipient FOREIGN KEY (EventId,RecipientUserId)
        REFERENCES dbo.LabRequestOutbox(EventId,RecipientUserId),
    CONSTRAINT FK_OrganizationNotificationReceipts_Source FOREIGN KEY (OrganizationId,RequestId,EventId)
        REFERENCES dbo.LabRequestAudit(OrganizationId,RequestId,EventId),
    CONSTRAINT FK_OrganizationNotificationReceipts_Recipient FOREIGN KEY (RecipientUserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_OrganizationNotificationReceipts_Outcome CHECK (Outcome IN ('created','skipped'))
);
