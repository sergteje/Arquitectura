CREATE TABLE dbo.LabRequestCommandReceipts (
    OrganizationId BIGINT NOT NULL,
    ActorUserId INT NOT NULL,
    Operation VARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    IdempotencyKey VARCHAR(128) COLLATE Latin1_General_100_BIN2 NOT NULL,
    RequestId BIGINT NOT NULL,
    PayloadHash BINARY(32) NOT NULL,
    ResponseJson NVARCHAR(1000) NOT NULL,
    CreatedAtUtc DATETIME2(7) NOT NULL,
    CONSTRAINT PK_LabRequestCommandReceipts PRIMARY KEY CLUSTERED (OrganizationId,ActorUserId,Operation,IdempotencyKey),
    CONSTRAINT FK_LabRequestCommandReceipts_Request FOREIGN KEY (OrganizationId,RequestId) REFERENCES dbo.LabRequests(OrganizationId,RequestId),
    CONSTRAINT FK_LabRequestCommandReceipts_Actor FOREIGN KEY (ActorUserId) REFERENCES dbo.Users(Id),
    CONSTRAINT CK_LabRequestCommandReceipts_Operation CHECK (Operation IN ('submit','approve','reject','execute') AND DATALENGTH(Operation)=LEN(Operation)),
    CONSTRAINT CK_LabRequestCommandReceipts_Key CHECK (DATALENGTH(IdempotencyKey) BETWEEN 1 AND 128 AND DATALENGTH(IdempotencyKey)=LEN(IdempotencyKey)
        AND TRANSLATE(IdempotencyKey,'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._:-',
            REPLICATE('x',66)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^x]%'),
    CONSTRAINT CK_LabRequestCommandReceipts_Response CHECK (ISJSON(ResponseJson,OBJECT)=1)
);
