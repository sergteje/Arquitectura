-- =============================================
-- UserTablePreferences: preferencias por usuario
-- =============================================
CREATE TABLE [dbo].[UserTablePreferences] (
    [Id]              INT            IDENTITY(1,1)  NOT NULL,
    [UserId]          INT            NOT NULL,
    [TableId]         INT            NOT NULL,
    [PreferencesJson] NVARCHAR(MAX)  NOT NULL,
    [SchemaVersion]   INT            DEFAULT(1)   NOT NULL,
    [Revision]        INT            DEFAULT(1)   NOT NULL,
    [CreatedAt]       DATETIME       DEFAULT(GETUTCDATE()) NULL,
    [UpdatedAt]       DATETIME       DEFAULT(GETUTCDATE()) NULL,
    CONSTRAINT [PK_UserTablePreferences] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_UserTablePreferences_TableDefinitions] FOREIGN KEY ([TableId]) REFERENCES [dbo].[TableDefinitions]([Id]) ON DELETE CASCADE,
    CONSTRAINT [UQ_UserTablePreferences_UserId_TableId] UNIQUE NONCLUSTERED ([UserId], [TableId]),
    CONSTRAINT [CK_UserTablePreferences_PreferencesJson] CHECK (ISJSON([PreferencesJson]) = 1),
    CONSTRAINT [CK_UserTablePreferences_SchemaVersion] CHECK ([SchemaVersion] >= 1),
    CONSTRAINT [CK_UserTablePreferences_Revision] CHECK ([Revision] >= 1)
);
GO
