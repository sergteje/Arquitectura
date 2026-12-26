-- =============================================
-- UserTablePreferencesHistory: auditoría de cambios
-- =============================================
CREATE TABLE [dbo].[UserTablePreferencesHistory] (
    [Id]              INT            IDENTITY(1,1)  NOT NULL,
    [UserId]          INT            NOT NULL,
    [OrganizationId] BIGINT NULL,
    [AccessMask] TINYINT NOT NULL CONSTRAINT [DF_UserTablePreferencesHistory_AccessMask] DEFAULT(0),
    [TableId]         INT            NOT NULL,
    [PreferencesJson] NVARCHAR(MAX)  NULL,
    [SchemaVersion]   INT            NULL,
    [Revision]        INT            NULL,
    [ChangedAt]       DATETIME       DEFAULT(GETUTCDATE()) NOT NULL,
    [ChangeType]      NVARCHAR(20)   NOT NULL,
    CONSTRAINT [CK_UserTablePreferencesHistory_Scope] CHECK (([OrganizationId] IS NULL AND [AccessMask]=0) OR ([OrganizationId] IS NOT NULL AND [OrganizationId]>0 AND [AccessMask] IN (1,2,5,6))),
    CONSTRAINT [PK_UserTablePreferencesHistory] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO
