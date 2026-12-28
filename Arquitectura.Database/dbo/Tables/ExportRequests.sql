-- =============================================
-- ExportRequests: solicitudes de exportación
-- =============================================
CREATE TABLE [dbo].[ExportRequests] (
    [Id]              INT            IDENTITY(1,1) NOT NULL,
    [RequestId]        UNIQUEIDENTIFIER NOT NULL,
    [UserId]           INT            NOT NULL,
    [OrganizationId] BIGINT NULL,
    [AccessMask] TINYINT NOT NULL CONSTRAINT [DF_ExportRequests_AccessMask] DEFAULT(0),
    [TableKey]         NVARCHAR(100)  NOT NULL,
    [FiltersJson]     NVARCHAR(MAX)  NULL,
    [SortColumn]       NVARCHAR(100)  NULL,
    [SortDirection]    NVARCHAR(4)   NULL,
    [Search]           NVARCHAR(200)  NULL,
    [SortingJson]     NVARCHAR(MAX)  NULL,
    [Page]             INT            NULL,
    [PageSize]         INT            NULL,
    [AllFiltered]      BIT            DEFAULT(0) NOT NULL,
    [Format]           NVARCHAR(4)    NOT NULL CONSTRAINT [DF_ExportRequests_Format] DEFAULT(N'csv'),
    [Status]           NVARCHAR(20)  NOT NULL,
    [FilePath]        NVARCHAR(500)  NULL,
    [FileName]        NVARCHAR(200)  NULL,
    [ErrorMessage]    NVARCHAR(MAX)  NULL,
    [CreatedAt]        DATETIME      DEFAULT(GETUTCDATE()) NOT NULL,
    [CompletedAt]     DATETIME      NULL,
    [ExpiresAt]        DATETIME      NULL,
    [ExecutionId]     UNIQUEIDENTIFIER NULL,
    [LeaseUntil]      DATETIME2      NULL,
    [DispatchAfter]   DATETIME2      NULL,
    [TraceParent]     VARCHAR(55) COLLATE Latin1_General_100_BIN2 NULL,
    [Attempts]        INT            NOT NULL CONSTRAINT [DF_ExportRequests_Attempts] DEFAULT(0),
    CONSTRAINT [CK_ExportRequests_Scope] CHECK (([OrganizationId] IS NULL AND [AccessMask]=0) OR ([OrganizationId] IS NOT NULL AND [OrganizationId]>0 AND [AccessMask] IN (1,2,5,6))),
    CONSTRAINT [CK_ExportRequests_ScopeTable] CHECK (([OrganizationId] IS NULL AND [TableKey]<>N'LabRequests') OR ([OrganizationId] IS NOT NULL AND [TableKey]=N'LabRequests')),
    CONSTRAINT [PK_ExportRequests] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [UQ_ExportRequests_RequestId] UNIQUE NONCLUSTERED ([RequestId] ASC),
    CONSTRAINT [CK_ExportRequests_Format] CHECK ([Format] COLLATE Latin1_General_100_BIN2 IN (N'csv', N'xlsx')),
    CONSTRAINT [CK_ExportRequests_SortingJson] CHECK ([SortingJson] IS NULL OR ISJSON([SortingJson]) = 1)
);
GO
CREATE NONCLUSTERED INDEX [IX_ExportRequests_OrganizationOwnerPanel]
    ON [dbo].[ExportRequests]([OrganizationId],[UserId],[CreatedAt])
    INCLUDE ([RequestId],[TableKey],[AccessMask],[Status],[Format],[FileName],[ExpiresAt]);
GO
