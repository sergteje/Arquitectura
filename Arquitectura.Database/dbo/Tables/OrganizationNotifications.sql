-- The composite audit/source and outbox/recipient constraints enforce the persisted event scope.
CREATE TABLE dbo.OrganizationNotifications (
    OrganizationId BIGINT NOT NULL,
    NotificationId BIGINT IDENTITY (1,1) NOT NULL,
    RecipientUserId INT NOT NULL,
    EventId UNIQUEIDENTIFIER NOT NULL,
    RequestId BIGINT NOT NULL,
    KindCode VARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    OccurredAtUtc DATETIME2(7) NOT NULL,
    ReadAtUtc DATETIME2(7) NULL,
    CONSTRAINT PK_OrganizationNotifications PRIMARY KEY (OrganizationId,NotificationId),
    CONSTRAINT UQ_OrganizationNotifications_EventRecipient UNIQUE (OrganizationId,RecipientUserId,EventId),
    CONSTRAINT FK_OrganizationNotifications_Membership FOREIGN KEY (OrganizationId,RecipientUserId)
        REFERENCES dbo.OrganizationMemberships(OrganizationId,UserId),
    CONSTRAINT FK_OrganizationNotifications_EventRecipient FOREIGN KEY (EventId,RecipientUserId)
        REFERENCES dbo.LabRequestOutbox(EventId,RecipientUserId),
    CONSTRAINT FK_OrganizationNotifications_Source FOREIGN KEY (OrganizationId,RequestId,EventId)
        REFERENCES dbo.LabRequestAudit(OrganizationId,RequestId,EventId),
    CONSTRAINT CK_OrganizationNotifications_Kind CHECK (KindCode IN
        ('lab-request.created','lab-request.updated','lab-request.submitted','lab-request.approved','lab-request.rejected','lab-request.executed'))
);
GO
CREATE INDEX IX_OrganizationNotifications_Inbox ON dbo.OrganizationNotifications(OrganizationId,RecipientUserId,NotificationId DESC)
    INCLUDE(EventId,RequestId,KindCode,OccurredAtUtc,ReadAtUtc);
GO
-- ReadAtUtc is a key so unread count seeks the NULL range; RequestId covers
-- the authorized source join. A regular index avoids filtered-index SET prerequisites.
CREATE INDEX IX_OrganizationNotifications_Unread ON dbo.OrganizationNotifications(OrganizationId,RecipientUserId,ReadAtUtc)
    INCLUDE(RequestId);
