CREATE TABLE dbo.OrganizationBranchMembers (
 OrganizationId BIGINT NOT NULL, BranchId BIGINT NOT NULL, UserId INT NOT NULL,
 CONSTRAINT PK_OrganizationBranchMembers PRIMARY KEY(OrganizationId,BranchId,UserId),
 CONSTRAINT FK_OrganizationBranchMembers_Branch FOREIGN KEY(OrganizationId,BranchId) REFERENCES dbo.OrganizationBranches(OrganizationId,BranchId),
 CONSTRAINT FK_OrganizationBranchMembers_User FOREIGN KEY(OrganizationId,UserId) REFERENCES dbo.OrganizationMemberships(OrganizationId,UserId)
);
