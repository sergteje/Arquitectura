-- Additive, idempotent scope migration; existing global records retain NULL organization and mask zero.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.UserTablePreferences','OrganizationId') IS NULL
    ALTER TABLE dbo.UserTablePreferences ADD OrganizationId BIGINT NULL;
IF COL_LENGTH('dbo.UserTablePreferences','AccessMask') IS NULL
    ALTER TABLE dbo.UserTablePreferences ADD AccessMask TINYINT NOT NULL CONSTRAINT DF_UserTablePreferences_AccessMask DEFAULT(0);
IF OBJECT_ID('dbo.CK_UserTablePreferences_Scope','C') IS NULL
    EXEC(N'ALTER TABLE dbo.UserTablePreferences WITH CHECK ADD CONSTRAINT CK_UserTablePreferences_Scope CHECK ((OrganizationId IS NULL AND AccessMask=0) OR (OrganizationId IS NOT NULL AND OrganizationId>0 AND AccessMask IN (1,2,5,6)));');
IF COL_LENGTH('dbo.UserTablePreferencesHistory','OrganizationId') IS NULL
    ALTER TABLE dbo.UserTablePreferencesHistory ADD OrganizationId BIGINT NULL;
IF COL_LENGTH('dbo.UserTablePreferencesHistory','AccessMask') IS NULL
    ALTER TABLE dbo.UserTablePreferencesHistory ADD AccessMask TINYINT NOT NULL CONSTRAINT DF_UserTablePreferencesHistory_AccessMask DEFAULT(0);
IF OBJECT_ID('dbo.CK_UserTablePreferencesHistory_Scope','C') IS NULL
    EXEC(N'ALTER TABLE dbo.UserTablePreferencesHistory WITH CHECK ADD CONSTRAINT CK_UserTablePreferencesHistory_Scope CHECK ((OrganizationId IS NULL AND AccessMask=0) OR (OrganizationId IS NOT NULL AND OrganizationId>0 AND AccessMask IN (1,2,5,6)));');
IF COL_LENGTH('dbo.UserTableViews','OrganizationId') IS NULL
    ALTER TABLE dbo.UserTableViews ADD OrganizationId BIGINT NULL;
IF COL_LENGTH('dbo.UserTableViews','AccessMask') IS NULL
    ALTER TABLE dbo.UserTableViews ADD AccessMask TINYINT NOT NULL CONSTRAINT DF_UserTableViews_AccessMask DEFAULT(0);
IF OBJECT_ID('dbo.CK_UserTableViews_Scope','C') IS NULL
    EXEC(N'ALTER TABLE dbo.UserTableViews WITH CHECK ADD CONSTRAINT CK_UserTableViews_Scope CHECK ((OrganizationId IS NULL AND AccessMask=0) OR (OrganizationId IS NOT NULL AND OrganizationId>0 AND AccessMask IN (1,2,5,6)));');
IF COL_LENGTH('dbo.ExportRequests','OrganizationId') IS NULL
    ALTER TABLE dbo.ExportRequests ADD OrganizationId BIGINT NULL;
IF COL_LENGTH('dbo.ExportRequests','AccessMask') IS NULL
    ALTER TABLE dbo.ExportRequests ADD AccessMask TINYINT NOT NULL CONSTRAINT DF_ExportRequests_AccessMask DEFAULT(0);
IF OBJECT_ID('dbo.CK_ExportRequests_Scope','C') IS NULL
    EXEC(N'ALTER TABLE dbo.ExportRequests WITH CHECK ADD CONSTRAINT CK_ExportRequests_Scope CHECK ((OrganizationId IS NULL AND AccessMask=0) OR (OrganizationId IS NOT NULL AND OrganizationId>0 AND AccessMask IN (1,2,5,6)));');
IF OBJECT_ID('dbo.CK_UserTableViews_ScopeSharing','C') IS NULL
    EXEC(N'ALTER TABLE dbo.UserTableViews WITH CHECK ADD CONSTRAINT CK_UserTableViews_ScopeSharing CHECK (OrganizationId IS NULL OR IsShared=0 OR (AccessMask & 2)=2);');
IF OBJECT_ID('dbo.CK_ExportRequests_ScopeTable','C') IS NULL
    EXEC(N'ALTER TABLE dbo.ExportRequests WITH CHECK ADD CONSTRAINT CK_ExportRequests_ScopeTable CHECK ((OrganizationId IS NULL AND TableKey<>N''LabRequests'') OR (OrganizationId IS NOT NULL AND TableKey=N''LabRequests''));');

-- Evolve unique keys only when still using the previous global key.
IF EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns c ON i.object_id=c.object_id AND i.index_id=c.index_id
    WHERE i.object_id=OBJECT_ID('dbo.UserTablePreferences') AND i.name='UQ_UserTablePreferences_UserId_TableId' AND c.key_ordinal>0
    GROUP BY i.name HAVING COUNT(*)=2)
BEGIN
    ALTER TABLE dbo.UserTablePreferences DROP CONSTRAINT UQ_UserTablePreferences_UserId_TableId;
    EXEC(N'ALTER TABLE dbo.UserTablePreferences ADD CONSTRAINT UQ_UserTablePreferences_UserId_TableId UNIQUE NONCLUSTERED(UserId,TableId,OrganizationId,AccessMask);');
END;
IF EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns c ON i.object_id=c.object_id AND i.index_id=c.index_id
    WHERE i.object_id=OBJECT_ID('dbo.UserTableViews') AND i.name='UQ_UserTableViews_UserId_TableId_Name' AND c.key_ordinal>0
    GROUP BY i.name HAVING COUNT(*)=3)
BEGIN
    ALTER TABLE dbo.UserTableViews DROP CONSTRAINT UQ_UserTableViews_UserId_TableId_Name;
    EXEC(N'ALTER TABLE dbo.UserTableViews ADD CONSTRAINT UQ_UserTableViews_UserId_TableId_Name UNIQUE NONCLUSTERED(UserId,TableId,OrganizationId,AccessMask,Name);');
END;
IF EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns c ON i.object_id=c.object_id AND i.index_id=c.index_id
    WHERE i.object_id=OBJECT_ID('dbo.UserTableViews') AND i.name='IX_UserTableViews_UserId_TableId' AND c.key_ordinal>0
    GROUP BY i.name HAVING COUNT(*)=2)
BEGIN
    DROP INDEX IX_UserTableViews_UserId_TableId ON dbo.UserTableViews;
    EXEC(N'CREATE NONCLUSTERED INDEX IX_UserTableViews_UserId_TableId ON dbo.UserTableViews(UserId,TableId,OrganizationId,AccessMask);');
END;
IF NOT EXISTS(SELECT 1 FROM sys.check_constraints WHERE object_id=OBJECT_ID('dbo.CK_OrganizationRolePermissions_KnownCode')
    AND definition LIKE '%requests.notes.read%')
BEGIN
    ALTER TABLE dbo.OrganizationRolePermissions DROP CONSTRAINT CK_OrganizationRolePermissions_KnownCode;
    EXEC(N'ALTER TABLE dbo.OrganizationRolePermissions WITH CHECK ADD CONSTRAINT CK_OrganizationRolePermissions_KnownCode CHECK (
        PermissionCode IN (''organizations.roles.manage'',''organizations.members.manage'',''requests.read'',''requests.read.own'',''requests.notes.read'',''requests.write'',
        ''requests.approve'',''documents.read'',''documents.write'',''documents.delete'',''jobs.read'',''jobs.manage'')
        AND DATALENGTH(PermissionCode)=LEN(PermissionCode));');
END;
COMMIT TRANSACTION;
GO
