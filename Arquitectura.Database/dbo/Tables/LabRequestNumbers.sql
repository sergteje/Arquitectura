CREATE TABLE dbo.LabRequestNumbers (
    OrganizationId BIGINT NOT NULL,
    RequestId BIGINT NOT NULL,
    FiscalYearId BIGINT NOT NULL,
    DocumentType VARCHAR(32) NOT NULL,
    Ordinal INT NOT NULL,
    DocumentNumber VARCHAR(19) NOT NULL,
    CONSTRAINT PK_LabRequestNumbers PRIMARY KEY(OrganizationId,RequestId),
    CONSTRAINT FK_LabRequestNumbers_Context FOREIGN KEY(OrganizationId,RequestId,FiscalYearId)
        REFERENCES dbo.LabRequestWorkContexts(OrganizationId,RequestId,FiscalYearId),
    CONSTRAINT FK_LabRequestNumbers_Series FOREIGN KEY(OrganizationId,FiscalYearId,DocumentType)
        REFERENCES dbo.OrganizationDocumentSeries(OrganizationId,FiscalYearId,DocumentType),
    CONSTRAINT UQ_LabRequestNumbers_Ordinal UNIQUE(OrganizationId,FiscalYearId,DocumentType,Ordinal),
    CONSTRAINT UQ_LabRequestNumbers_Number UNIQUE(OrganizationId,FiscalYearId,DocumentType,DocumentNumber),
    CONSTRAINT CK_LabRequestNumbers_Ordinal CHECK(Ordinal BETWEEN 1 AND 999999)
);
