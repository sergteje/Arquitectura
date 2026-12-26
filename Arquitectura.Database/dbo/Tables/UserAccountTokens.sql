CREATE TABLE dbo.UserAccountTokens (
    UserId INT NOT NULL,
    Purpose TINYINT NOT NULL,
    TokenHash NVARCHAR(71) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EmailFingerprint VARBINARY(32) NOT NULL,
    CreatedAt DATETIME2 NOT NULL,
    ExpiresAt DATETIME2 NOT NULL,
    CONSTRAINT PK_UserAccountTokens PRIMARY KEY (UserId, Purpose),
    CONSTRAINT UQ_UserAccountTokens_TokenHash UNIQUE (TokenHash),
    CONSTRAINT FK_UserAccountTokens_Users FOREIGN KEY (UserId) REFERENCES dbo.Users(Id) ON DELETE CASCADE,
    CONSTRAINT CK_UserAccountTokens_Purpose CHECK (Purpose IN (1, 2)),
    CONSTRAINT CK_UserAccountTokens_Expiry CHECK (ExpiresAt > CreatedAt)
);
