CREATE TABLE [dbo].[Organizations] (
    [Id] BIGINT IDENTITY (1, 1) NOT NULL,
    [Name] NVARCHAR (200) NOT NULL,
    [IsActive] BIT NOT NULL,
    CONSTRAINT [PK_Organizations] PRIMARY KEY CLUSTERED ([Id]),
    CONSTRAINT [CK_Organizations_Name] CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
);
