CREATE TABLE [dbo].[LabRequestCustomOptions] (
    [OrganizationId] BIGINT NOT NULL,
    [FieldId] BIGINT NOT NULL,
    [FieldType] VARCHAR (8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [OptionCode] VARCHAR (32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [Label] NVARCHAR (120) NOT NULL,
    CONSTRAINT [PK_LabRequestCustomOptions] PRIMARY KEY CLUSTERED ([OrganizationId], [FieldId], [OptionCode]),
    CONSTRAINT [FK_LabRequestCustomOptions_Fields] FOREIGN KEY ([OrganizationId], [FieldId], [FieldType]) REFERENCES [dbo].[LabRequestCustomFields] ([OrganizationId], [FieldId], [FieldType]),
    CONSTRAINT [CK_LabRequestCustomOptions_Type] CHECK ([FieldType] = 'enum' AND DATALENGTH([FieldType])=4),
    CONSTRAINT [CK_LabRequestCustomOptions_Code] CHECK (DATALENGTH([OptionCode]) BETWEEN 1 AND 32 AND DATALENGTH([OptionCode])=LEN([OptionCode]) AND [OptionCode] LIKE '[A-Za-z0-9]%' AND [OptionCode] NOT LIKE '%[^A-Za-z0-9_-]%'),
    CONSTRAINT [CK_LabRequestCustomOptions_Label] CHECK (LEN(LTRIM(RTRIM([Label]))) > 0)
);
