CREATE TABLE [dbo].[LabRequests] (
    [OrganizationId] BIGINT NOT NULL,
    [RequestId] BIGINT IDENTITY (1, 1) NOT NULL,
    [Subject] NVARCHAR (200) NOT NULL,
    [Notes] NVARCHAR (1000) NULL,
    [State] VARCHAR (16) NOT NULL,
    [CreatedByUserId] INT NOT NULL,
    [UpdatedByUserId] INT NOT NULL,
    [CreatedAtUtc] DATETIME2 (7) NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_LabRequests] PRIMARY KEY CLUSTERED ([OrganizationId], [RequestId]),
    CONSTRAINT [FK_LabRequests_Organizations] FOREIGN KEY ([OrganizationId]) REFERENCES [dbo].[Organizations] ([Id]),
    CONSTRAINT [FK_LabRequests_CreatedBy] FOREIGN KEY ([CreatedByUserId]) REFERENCES [dbo].[Users] ([Id]),
    CONSTRAINT [FK_LabRequests_UpdatedBy] FOREIGN KEY ([UpdatedByUserId]) REFERENCES [dbo].[Users] ([Id]),
    CONSTRAINT [CK_LabRequests_Subject] CHECK (LEN(LTRIM(RTRIM([Subject]))) > 0),
    CONSTRAINT [CK_LabRequests_State] CHECK ([State] IN ('draft','submitted'))
);
