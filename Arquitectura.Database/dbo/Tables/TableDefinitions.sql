-- =============================================
-- TableDefinitions: define las entidades dinámicas
-- =============================================
CREATE TABLE [dbo].[TableDefinitions] (
    [Id]                    INT            IDENTITY(1,1)  NOT NULL,
    [TableKey]              NVARCHAR(100)  NOT NULL,
    [DisplayName]           NVARCHAR(200)  NOT NULL,
    [Description]           NVARCHAR(500)  NULL,
    [DefaultPageSize]       INT            DEFAULT(10)   NOT NULL,
    [MaxPageSize]           INT            DEFAULT(100)  NOT NULL,
    [DefaultDensity]        NVARCHAR(20)   DEFAULT('comfortable') NOT NULL,
    [DefinitionVersion]     INT            DEFAULT(1)    NOT NULL,
    [AllowGlobalSearch]     BIT            DEFAULT(1)    NOT NULL,
    [AllowColumnReorder]    BIT            DEFAULT(1)    NOT NULL,
    [AllowColumnResize]     BIT            DEFAULT(1)    NOT NULL,
    [AllowColumnVisibility] BIT            DEFAULT(1)    NOT NULL,
    [AllowColumnPinning]    BIT            DEFAULT(1)    NOT NULL,
    [AllowSelection]        BIT            DEFAULT(1)    NOT NULL,
    [AllowExport]           BIT            DEFAULT(0)    NOT NULL,
    [IsActive]              BIT            DEFAULT(1)    NOT NULL,
    [CreatedAt]             DATETIME       DEFAULT(GETUTCDATE()) NULL,
    [UpdatedAt]             DATETIME       NULL,
    CONSTRAINT [PK_TableDefinitions] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [UQ_TableDefinitions_TableKey] UNIQUE NONCLUSTERED ([TableKey] ASC),
    CONSTRAINT [CK_TableDefinitions_MaxPageSize] CHECK ([MaxPageSize] > 0),
    CONSTRAINT [CK_TableDefinitions_DefaultPageSize] CHECK ([DefaultPageSize] > 0 AND [DefaultPageSize] <= [MaxPageSize]),
    CONSTRAINT [CK_TableDefinitions_DefinitionVersion] CHECK ([DefinitionVersion] >= 1)
);
GO
