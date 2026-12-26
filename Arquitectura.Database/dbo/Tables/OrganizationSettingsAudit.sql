CREATE TABLE dbo.OrganizationSettingsAudit (
    Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    OrganizationId BIGINT NOT NULL,
    BranchId BIGINT NULL,
    ActorUserId INT NOT NULL,
    OldImportEnabled BIT NULL,
    NewImportEnabled BIT NULL,
    OldDefaultPageSize INT NULL,
    NewDefaultPageSize INT NULL,
    OccurredAtUtc DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT FK_OrganizationSettingsAudit_Organization FOREIGN KEY (OrganizationId) REFERENCES dbo.Organizations(Id),
    CONSTRAINT FK_OrganizationSettingsAudit_Branch FOREIGN KEY (OrganizationId,BranchId) REFERENCES dbo.OrganizationBranches(OrganizationId,BranchId)
);
GO
CREATE INDEX IX_OrganizationSettingsAudit_Scope ON dbo.OrganizationSettingsAudit(OrganizationId,BranchId,Id);
