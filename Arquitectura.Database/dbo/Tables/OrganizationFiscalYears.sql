CREATE TABLE dbo.OrganizationFiscalYears (
 OrganizationId BIGINT NOT NULL, FiscalYearId BIGINT IDENTITY NOT NULL, Name NVARCHAR(100) NOT NULL, StartsOn DATE NOT NULL, EndsOn DATE NOT NULL,
 CONSTRAINT PK_OrganizationFiscalYears PRIMARY KEY(OrganizationId,FiscalYearId),
 CONSTRAINT FK_OrganizationFiscalYears_Org FOREIGN KEY(OrganizationId) REFERENCES dbo.Organizations(Id),
 CONSTRAINT UQ_OrganizationFiscalYears_Name UNIQUE(OrganizationId,Name),
 CONSTRAINT CK_OrganizationFiscalYears_Dates CHECK(StartsOn<=EndsOn)
);
