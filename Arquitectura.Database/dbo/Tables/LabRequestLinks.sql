CREATE TABLE dbo.LabRequestLinks (
    OrganizationId BIGINT NOT NULL,
    EarlierRequestId BIGINT NOT NULL,
    LaterRequestId BIGINT NOT NULL,
    Kind VARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    EarlierVersion BINARY(8) NOT NULL,
    LaterVersion BINARY(8) NOT NULL,
    LinkedByUserId INT NOT NULL,
    LinkedAtUtc DATETIME2(7) NOT NULL,
    CONSTRAINT PK_LabRequestLinks PRIMARY KEY(OrganizationId,EarlierRequestId,LaterRequestId,Kind),
    CONSTRAINT FK_LabRequestLinks_Earlier FOREIGN KEY(OrganizationId,EarlierRequestId) REFERENCES dbo.LabRequests(OrganizationId,RequestId),
    CONSTRAINT FK_LabRequestLinks_Later FOREIGN KEY(OrganizationId,LaterRequestId) REFERENCES dbo.LabRequests(OrganizationId,RequestId),
    CONSTRAINT FK_LabRequestLinks_Actor FOREIGN KEY(LinkedByUserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_LabRequestLinks_Order CHECK(EarlierRequestId<LaterRequestId),
    CONSTRAINT CK_LabRequestLinks_Kind CHECK(Kind IN ('related','predecessor','replacement'))
);
GO
CREATE INDEX IX_LabRequestLinks_Later ON dbo.LabRequestLinks(OrganizationId,LaterRequestId,EarlierRequestId);
