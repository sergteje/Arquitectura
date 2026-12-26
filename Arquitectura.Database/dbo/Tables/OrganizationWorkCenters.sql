CREATE TABLE dbo.OrganizationWorkCenters (
 OrganizationId BIGINT NOT NULL, BranchId BIGINT NOT NULL, WorkCenterId BIGINT IDENTITY NOT NULL, Name NVARCHAR(100) NOT NULL,
 CONSTRAINT PK_OrganizationWorkCenters PRIMARY KEY(OrganizationId,BranchId,WorkCenterId),
 CONSTRAINT FK_OrganizationWorkCenters_Branch FOREIGN KEY(OrganizationId,BranchId) REFERENCES dbo.OrganizationBranches(OrganizationId,BranchId),
 CONSTRAINT UQ_OrganizationWorkCenters_Name UNIQUE(OrganizationId,BranchId,Name),
 CONSTRAINT CK_OrganizationWorkCenters_Name CHECK (LEN(LTRIM(RTRIM(Name)))>0)
);
