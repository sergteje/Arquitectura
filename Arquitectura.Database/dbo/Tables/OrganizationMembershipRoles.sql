CREATE TABLE dbo.OrganizationMembershipRoles (
    OrganizationId BIGINT NOT NULL,
    UserId INT NOT NULL,
    RoleId BIGINT NOT NULL,
    CONSTRAINT PK_OrganizationMembershipRoles PRIMARY KEY (OrganizationId, UserId, RoleId),
    CONSTRAINT FK_OrganizationMembershipRoles_Membership FOREIGN KEY (OrganizationId, UserId)
        REFERENCES dbo.OrganizationMemberships(OrganizationId, UserId),
    CONSTRAINT FK_OrganizationMembershipRoles_Role FOREIGN KEY (OrganizationId, RoleId)
        REFERENCES dbo.OrganizationRoles(OrganizationId, RoleId)
);
GO
CREATE INDEX IX_OrganizationMembershipRoles_Role ON dbo.OrganizationMembershipRoles(OrganizationId, RoleId, UserId);
