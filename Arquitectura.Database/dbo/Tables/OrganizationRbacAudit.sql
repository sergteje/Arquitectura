CREATE TABLE dbo.OrganizationRbacAudit (
    Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    OrganizationId BIGINT NOT NULL,
    ActorUserId INT NOT NULL,
    ActionCode VARCHAR(32) NOT NULL,
    TargetId BIGINT NOT NULL,
    OccurredAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_OrganizationRbacAudit_Organization FOREIGN KEY (OrganizationId) REFERENCES dbo.Organizations(Id),
    CONSTRAINT CK_OrganizationRbacAudit_Action CHECK (ActionCode IN ('role.create','role.update','member.set','invitation.create','invitation.revoke','invitation.accept'))
);
GO
CREATE INDEX IX_OrganizationRbacAudit_Organization ON dbo.OrganizationRbacAudit(OrganizationId, Id);
