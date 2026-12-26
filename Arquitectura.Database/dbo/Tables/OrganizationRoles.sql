CREATE TABLE dbo.OrganizationRoles (
    OrganizationId BIGINT NOT NULL,
    RoleId BIGINT IDENTITY (1,1) NOT NULL,
    Name NVARCHAR(100) NOT NULL,
    CONSTRAINT PK_OrganizationRoles PRIMARY KEY (OrganizationId, RoleId),
    CONSTRAINT UQ_OrganizationRoles_Name UNIQUE (OrganizationId, Name),
    CONSTRAINT FK_OrganizationRoles_Organization FOREIGN KEY (OrganizationId) REFERENCES dbo.Organizations(Id),
    CONSTRAINT CK_OrganizationRoles_Name CHECK (LEN(LTRIM(RTRIM(Name))) > 0)
);
