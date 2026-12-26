CREATE TABLE [dbo].[LabRequestLines] (
    [OrganizationId] BIGINT NOT NULL,
    [RequestId] BIGINT NOT NULL,
    [LineNumber] INT NOT NULL,
    [Text] NVARCHAR (200) NOT NULL,
    CONSTRAINT [PK_LabRequestLines] PRIMARY KEY CLUSTERED ([OrganizationId], [RequestId], [LineNumber]),
    CONSTRAINT [FK_LabRequestLines_LabRequests] FOREIGN KEY ([OrganizationId], [RequestId]) REFERENCES [dbo].[LabRequests] ([OrganizationId], [RequestId]),
    CONSTRAINT [CK_LabRequestLines_LineNumber] CHECK ([LineNumber] BETWEEN 1 AND 50),
    CONSTRAINT [CK_LabRequestLines_Text] CHECK (LEN(LTRIM(RTRIM([Text]))) > 0)
);
