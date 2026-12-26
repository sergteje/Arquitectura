CREATE TABLE dbo.OrganizationFiscalPeriods (
 OrganizationId BIGINT NOT NULL, FiscalYearId BIGINT NOT NULL, PeriodId BIGINT IDENTITY NOT NULL, Name NVARCHAR(100) NOT NULL, StartsOn DATE NOT NULL, EndsOn DATE NOT NULL, IsClosed BIT NOT NULL,
 CONSTRAINT PK_OrganizationFiscalPeriods PRIMARY KEY(OrganizationId,FiscalYearId,PeriodId),
 CONSTRAINT FK_OrganizationFiscalPeriods_Year FOREIGN KEY(OrganizationId,FiscalYearId) REFERENCES dbo.OrganizationFiscalYears(OrganizationId,FiscalYearId),
 CONSTRAINT UQ_OrganizationFiscalPeriods_Name UNIQUE(OrganizationId,FiscalYearId,Name),
 CONSTRAINT CK_OrganizationFiscalPeriods_Dates CHECK(StartsOn<=EndsOn)
);
