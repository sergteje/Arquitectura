CREATE TABLE dbo.OrganizationSettings (
    OrganizationId BIGINT NOT NULL,
    BranchId BIGINT NULL,
    ImportEnabled BIT NULL,
    DefaultPageSize INT NULL,
    Version ROWVERSION NOT NULL,
    CONSTRAINT FK_OrganizationSettings_Organization FOREIGN KEY (OrganizationId) REFERENCES dbo.Organizations(Id),
    CONSTRAINT FK_OrganizationSettings_Branch FOREIGN KEY (OrganizationId,BranchId) REFERENCES dbo.OrganizationBranches(OrganizationId,BranchId),
    CONSTRAINT CK_OrganizationSettings_PageSize CHECK (DefaultPageSize BETWEEN 10 AND 100)
);
GO
CREATE UNIQUE INDEX UX_OrganizationSettings_Company ON dbo.OrganizationSettings(OrganizationId) WHERE BranchId IS NULL;
GO
CREATE UNIQUE INDEX UX_OrganizationSettings_Branch ON dbo.OrganizationSettings(OrganizationId,BranchId) WHERE BranchId IS NOT NULL;
