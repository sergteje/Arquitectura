CREATE TABLE [dbo].[LabRequestCustomValues] (
    [OrganizationId] BIGINT NOT NULL,
    [RequestId] BIGINT NOT NULL,
    [FieldId] BIGINT NOT NULL,
    [FieldType] VARCHAR (8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [TextValue] NVARCHAR (500) NULL,
    [DecimalValue] DECIMAL (18, 4) NULL,
    [BooleanValue] BIT NULL,
    [DateValue] DATE NULL,
    [EnumValue] VARCHAR (32) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT [PK_LabRequestCustomValues] PRIMARY KEY CLUSTERED ([OrganizationId], [RequestId], [FieldId]),
    CONSTRAINT [FK_LabRequestCustomValues_Requests] FOREIGN KEY ([OrganizationId], [RequestId]) REFERENCES [dbo].[LabRequests] ([OrganizationId], [RequestId]),
    CONSTRAINT [FK_LabRequestCustomValues_Fields] FOREIGN KEY ([OrganizationId], [FieldId], [FieldType]) REFERENCES [dbo].[LabRequestCustomFields] ([OrganizationId], [FieldId], [FieldType]),
    CONSTRAINT [FK_LabRequestCustomValues_Options] FOREIGN KEY ([OrganizationId], [FieldId], [EnumValue]) REFERENCES [dbo].[LabRequestCustomOptions] ([OrganizationId], [FieldId], [OptionCode]),
    CONSTRAINT [CK_LabRequestCustomValues_Type] CHECK (DATALENGTH([FieldType])=LEN([FieldType])),
    CONSTRAINT [CK_LabRequestCustomValues_Value] CHECK (
        ([FieldType]='text' AND [TextValue] IS NOT NULL AND [DecimalValue] IS NULL AND [BooleanValue] IS NULL AND [DateValue] IS NULL AND [EnumValue] IS NULL)
        OR ([FieldType]='decimal' AND [TextValue] IS NULL AND [DecimalValue] IS NOT NULL AND [BooleanValue] IS NULL AND [DateValue] IS NULL AND [EnumValue] IS NULL)
        OR ([FieldType]='boolean' AND [TextValue] IS NULL AND [DecimalValue] IS NULL AND [BooleanValue] IS NOT NULL AND [DateValue] IS NULL AND [EnumValue] IS NULL)
        OR ([FieldType]='date' AND [TextValue] IS NULL AND [DecimalValue] IS NULL AND [BooleanValue] IS NULL AND [DateValue] IS NOT NULL AND [EnumValue] IS NULL)
        OR ([FieldType]='enum' AND [TextValue] IS NULL AND [DecimalValue] IS NULL AND [BooleanValue] IS NULL AND [DateValue] IS NULL AND [EnumValue] IS NOT NULL AND DATALENGTH([EnumValue])=LEN([EnumValue]))
    )
);
