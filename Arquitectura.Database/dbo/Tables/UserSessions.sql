CREATE TABLE [dbo].[UserSessions] (
    [SessionId] UNIQUEIDENTIFIER NOT NULL,
    [UserId] INT NOT NULL,
    [RefreshTokenHash] NVARCHAR(71) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [ExpiresAt] DATETIME2 NOT NULL,
    CONSTRAINT [PK_UserSessions] PRIMARY KEY ([SessionId]),
    CONSTRAINT [FK_UserSessions_Users] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users]([Id]) ON DELETE CASCADE,
    CONSTRAINT [UQ_UserSessions_RefreshTokenHash] UNIQUE ([RefreshTokenHash])
);
GO
CREATE INDEX [IX_UserSessions_UserId_ExpiresAt] ON [dbo].[UserSessions]([UserId], [ExpiresAt]);
