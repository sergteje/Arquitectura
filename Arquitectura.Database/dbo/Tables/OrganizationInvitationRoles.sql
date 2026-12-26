CREATE TABLE dbo.OrganizationInvitationRoles (
    OrganizationId BIGINT NOT NULL,
    InvitationId BIGINT NOT NULL,
    RoleId BIGINT NOT NULL,
    CONSTRAINT PK_OrganizationInvitationRoles PRIMARY KEY (OrganizationId,InvitationId,RoleId),
    CONSTRAINT FK_OrganizationInvitationRoles_Invitation FOREIGN KEY (OrganizationId,InvitationId)
        REFERENCES dbo.OrganizationInvitations(OrganizationId,InvitationId),
    CONSTRAINT FK_OrganizationInvitationRoles_Role FOREIGN KEY (OrganizationId,RoleId)
        REFERENCES dbo.OrganizationRoles(OrganizationId,RoleId)
);
