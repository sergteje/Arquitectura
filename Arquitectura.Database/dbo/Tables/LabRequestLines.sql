CREATE TABLE [dbo].[LabRequestLines] (
    [OrganizationId] BIGINT NOT NULL,
    [RequestId] BIGINT NOT NULL,
    [LineNumber] INT NOT NULL,
    [Text] NVARCHAR (200) NOT NULL,
    [QuantityMilli] BIGINT NULL,
    [UnitPriceMinor] BIGINT NULL,
    [LineTotalMinor] BIGINT NULL,
    CONSTRAINT [CK_LabRequestLines_Pricing] CHECK (
        ([QuantityMilli] IS NULL AND [UnitPriceMinor] IS NULL AND [LineTotalMinor] IS NULL)
        OR ([QuantityMilli] IS NOT NULL AND [UnitPriceMinor] IS NOT NULL AND [LineTotalMinor] IS NOT NULL
            AND [QuantityMilli]>0 AND [UnitPriceMinor]>=0 AND [LineTotalMinor]>=0
            AND CONVERT(DECIMAL(38,0),[QuantityMilli])*CONVERT(DECIMAL(38,0),[UnitPriceMinor])
                >= CONVERT(DECIMAL(38,0),[LineTotalMinor])*1000-500
            AND CONVERT(DECIMAL(38,0),[QuantityMilli])*CONVERT(DECIMAL(38,0),[UnitPriceMinor])
                < CONVERT(DECIMAL(38,0),[LineTotalMinor])*1000+500)),
    CONSTRAINT [PK_LabRequestLines] PRIMARY KEY CLUSTERED ([OrganizationId], [RequestId], [LineNumber]),
    CONSTRAINT [FK_LabRequestLines_LabRequests] FOREIGN KEY ([OrganizationId], [RequestId]) REFERENCES [dbo].[LabRequests] ([OrganizationId], [RequestId]),
    CONSTRAINT [CK_LabRequestLines_LineNumber] CHECK ([LineNumber] BETWEEN 1 AND 50),
    CONSTRAINT [CK_LabRequestLines_Text] CHECK (LEN(LTRIM(RTRIM([Text]))) > 0)
);
