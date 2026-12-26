CREATE TABLE [dbo].[LabRequestCustomSchemas] (
    [OrganizationId] BIGINT NOT NULL,
    [UpdatedAtUtc] DATETIME2 (7) NOT NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_LabRequestCustomSchemas] PRIMARY KEY CLUSTERED ([OrganizationId]),
    CONSTRAINT [FK_LabRequestCustomSchemas_Organizations] FOREIGN KEY ([OrganizationId]) REFERENCES [dbo].[Organizations] ([Id])
);
