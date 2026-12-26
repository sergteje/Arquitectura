CREATE TABLE dbo.OrganizationRolePermissions (
    OrganizationId BIGINT NOT NULL,
    RoleId BIGINT NOT NULL,
    PermissionCode VARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_OrganizationRolePermissions PRIMARY KEY (OrganizationId, RoleId, PermissionCode),
    CONSTRAINT FK_OrganizationRolePermissions_Role FOREIGN KEY (OrganizationId, RoleId)
        REFERENCES dbo.OrganizationRoles(OrganizationId, RoleId),
    CONSTRAINT CK_OrganizationRolePermissions_KnownCode CHECK (
        PermissionCode IN ('organizations.roles.manage', 'organizations.members.manage', 'requests.read', 'requests.read.own', 'requests.audit.read', 'requests.notes.read', 'requests.customFields.manage', 'requests.write', 'requests.approve', 'requests.execute', 'documents.read', 'documents.write', 'documents.delete', 'jobs.read', 'jobs.manage', 'notifications.read.own')
        AND DATALENGTH(PermissionCode)=LEN(PermissionCode))
);
