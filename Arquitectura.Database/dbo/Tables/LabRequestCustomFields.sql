CREATE TABLE [dbo].[LabRequestCustomFields] (
    [OrganizationId] BIGINT NOT NULL,
    [FieldId] BIGINT IDENTITY (1, 1) NOT NULL,
    [Label] NVARCHAR (120) NOT NULL,
    [FieldType] VARCHAR (8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [IsRequired] BIT NOT NULL,
    [IsActive] BIT NOT NULL,
    CONSTRAINT [PK_LabRequestCustomFields] PRIMARY KEY CLUSTERED ([OrganizationId], [FieldId]),
    CONSTRAINT [UQ_LabRequestCustomFields_Type] UNIQUE ([OrganizationId], [FieldId], [FieldType]),
    CONSTRAINT [FK_LabRequestCustomFields_Schemas] FOREIGN KEY ([OrganizationId]) REFERENCES [dbo].[LabRequestCustomSchemas] ([OrganizationId]),
    CONSTRAINT [CK_LabRequestCustomFields_Label] CHECK (LEN(LTRIM(RTRIM([Label]))) > 0),
    CONSTRAINT [CK_LabRequestCustomFields_Type] CHECK (DATALENGTH([FieldType])=LEN([FieldType]) AND [FieldType] IN ('text','decimal','boolean','date','enum'))
);
