CREATE TABLE dbo.OrganizationWorkContextAudit (
 OrganizationId BIGINT NOT NULL, AuditId BIGINT IDENTITY NOT NULL, ActorUserId INT NOT NULL, Action VARCHAR(16) NOT NULL, TargetId BIGINT NOT NULL, TargetUserId INT NULL, OccurredAtUtc DATETIME2(7) NOT NULL,
 CONSTRAINT PK_OrganizationWorkContextAudit PRIMARY KEY(OrganizationId,AuditId),
 CONSTRAINT FK_OrganizationWorkContextAudit_Org FOREIGN KEY(OrganizationId) REFERENCES dbo.Organizations(Id),
 CONSTRAINT FK_OrganizationWorkContextAudit_User FOREIGN KEY(ActorUserId) REFERENCES dbo.Users(Id)
);
