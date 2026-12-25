-- =============================================
-- ExportRequests: solicitudes de exportación
-- =============================================
CREATE TABLE [dbo].[ExportRequests] (
    [Id]              INT            IDENTITY(1,1) NOT NULL,
    [RequestId]        UNIQUEIDENTIFIER NOT NULL,
    [UserId]           INT            NOT NULL,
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
    [Attempts]        INT            NOT NULL CONSTRAINT [DF_ExportRequests_Attempts] DEFAULT(0),
    CONSTRAINT [PK_ExportRequests] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [UQ_ExportRequests_RequestId] UNIQUE NONCLUSTERED ([RequestId] ASC),
    CONSTRAINT [CK_ExportRequests_Format] CHECK ([Format] COLLATE Latin1_General_100_BIN2 IN (N'csv', N'xlsx')),
    CONSTRAINT [CK_ExportRequests_SortingJson] CHECK ([SortingJson] IS NULL OR ISJSON([SortingJson]) = 1)
);
GO
