-- =============================================
-- UserTableViews: vistas personales por usuario y tabla
-- =============================================
CREATE TABLE [dbo].[UserTableViews] (
    [Id]                INT            IDENTITY(1,1)  NOT NULL,
    [UserId]            INT            NOT NULL,
    [OrganizationId] BIGINT NULL,
    [AccessMask] TINYINT NOT NULL CONSTRAINT [DF_UserTableViews_AccessMask] DEFAULT(0),
    [TableId]           INT            NOT NULL,
    [Name]              NVARCHAR(100)  NOT NULL,
    [Description]       NVARCHAR(500)  NULL,
    [ConfigurationJson] NVARCHAR(MAX)  NOT NULL,
    [IsDefault]         BIT            DEFAULT(0)    NOT NULL,
    [IsShared]          BIT            DEFAULT(0)    NOT NULL,
    [CreatedAt]         DATETIME       DEFAULT(GETUTCDATE()) NULL,
    [UpdatedAt]         DATETIME       DEFAULT(GETUTCDATE()) NULL,
    CONSTRAINT [CK_UserTableViews_Scope] CHECK (([OrganizationId] IS NULL AND [AccessMask]=0) OR ([OrganizationId] IS NOT NULL AND [OrganizationId]>0 AND [AccessMask] IN (1,2,5,6))),
    CONSTRAINT [CK_UserTableViews_ScopeSharing] CHECK ([OrganizationId] IS NULL OR [IsShared]=0 OR ([AccessMask] & 2)=2),
    CONSTRAINT [PK_UserTableViews] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_UserTableViews_TableDefinitions] FOREIGN KEY ([TableId]) REFERENCES [dbo].[TableDefinitions]([Id]) ON DELETE CASCADE,
    CONSTRAINT [UQ_UserTableViews_UserId_TableId_Name] UNIQUE NONCLUSTERED ([UserId], [TableId], [OrganizationId], [AccessMask], [Name]),
    CONSTRAINT [CK_UserTableViews_ConfigurationJson] CHECK (ISJSON([ConfigurationJson]) = 1)
);
GO

CREATE NONCLUSTERED INDEX [IX_UserTableViews_UserId_TableId]
    ON [dbo].[UserTableViews] ([UserId] ASC, [TableId] ASC, [OrganizationId] ASC, [AccessMask] ASC);
GO
