CREATE TABLE [dbo].[OrganizationMemberships] (
    [OrganizationId] BIGINT NOT NULL,
    [UserId] INT NOT NULL,
    [IsActive] BIT NOT NULL,
    CONSTRAINT [PK_OrganizationMemberships] PRIMARY KEY CLUSTERED ([OrganizationId], [UserId]),
    CONSTRAINT [FK_OrganizationMemberships_Organizations] FOREIGN KEY ([OrganizationId]) REFERENCES [dbo].[Organizations] ([Id]),
    CONSTRAINT [FK_OrganizationMemberships_Users] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id])
);
GO
CREATE NONCLUSTERED INDEX [IX_OrganizationMemberships_UserId]
    ON [dbo].[OrganizationMemberships] ([UserId], [OrganizationId]) INCLUDE ([IsActive]);
