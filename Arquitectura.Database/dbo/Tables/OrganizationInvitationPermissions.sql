-- Immutable grant snapshot, intentionally not a live role-permission foreign key.
-- Changing a role must not be prevented by an outstanding invitation; the snapshot is rechecked at acceptance.
CREATE TABLE dbo.OrganizationInvitationPermissions (
    OrganizationId BIGINT NOT NULL,
    InvitationId BIGINT NOT NULL,
    RoleId BIGINT NOT NULL,
    PermissionCode VARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_OrganizationInvitationPermissions PRIMARY KEY (OrganizationId,InvitationId,RoleId,PermissionCode),
    CONSTRAINT FK_OrganizationInvitationPermissions_InvitationRole FOREIGN KEY (OrganizationId,InvitationId,RoleId)
        REFERENCES dbo.OrganizationInvitationRoles(OrganizationId,InvitationId,RoleId)
);
