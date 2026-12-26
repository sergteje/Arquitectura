CREATE TABLE dbo.OrganizationBranches (
 OrganizationId BIGINT NOT NULL, BranchId BIGINT IDENTITY NOT NULL, Name NVARCHAR(100) NOT NULL,
 CONSTRAINT PK_OrganizationBranches PRIMARY KEY(OrganizationId,BranchId),
 CONSTRAINT FK_OrganizationBranches_Org FOREIGN KEY(OrganizationId) REFERENCES dbo.Organizations(Id),
 CONSTRAINT UQ_OrganizationBranches_Name UNIQUE(OrganizationId,Name),
 CONSTRAINT CK_OrganizationBranches_Name CHECK (LEN(LTRIM(RTRIM(Name)))>0)
);
