-- Additive permission catalog; no automatic role grants.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF NOT EXISTS(SELECT 1 FROM sys.check_constraints WHERE object_id=OBJECT_ID('dbo.CK_OrganizationRolePermissions_KnownCode')
    AND definition LIKE '%requests.audit.read%')
BEGIN
    ALTER TABLE dbo.OrganizationRolePermissions DROP CONSTRAINT CK_OrganizationRolePermissions_KnownCode;
    EXEC(N'ALTER TABLE dbo.OrganizationRolePermissions WITH CHECK ADD CONSTRAINT CK_OrganizationRolePermissions_KnownCode CHECK (
        PermissionCode IN (''organizations.roles.manage'',''organizations.members.manage'',''requests.read'',''requests.read.own'',
        ''requests.audit.read'',''requests.notes.read'',''requests.customFields.manage'',''requests.write'',''requests.approve'',''requests.execute'',
        ''documents.read'',''documents.write'',''documents.delete'',''jobs.read'',''jobs.manage'',''notifications.read.own'')
        AND DATALENGTH(PermissionCode)=LEN(PermissionCode));');
END;
COMMIT TRANSACTION;
GO
