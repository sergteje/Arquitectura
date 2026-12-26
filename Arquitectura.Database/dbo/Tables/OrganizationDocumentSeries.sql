CREATE TABLE dbo.OrganizationDocumentSeries (
    OrganizationId BIGINT NOT NULL,
    FiscalYearId BIGINT NOT NULL,
    DocumentType VARCHAR(32) NOT NULL,
    Prefix VARCHAR(12) NOT NULL,
    LastIssued INT NOT NULL CONSTRAINT DF_OrganizationDocumentSeries_LastIssued DEFAULT(0),
    Version ROWVERSION NOT NULL,
    CONSTRAINT PK_OrganizationDocumentSeries PRIMARY KEY(OrganizationId,FiscalYearId,DocumentType),
    CONSTRAINT FK_OrganizationDocumentSeries_Year FOREIGN KEY(OrganizationId,FiscalYearId) REFERENCES dbo.OrganizationFiscalYears(OrganizationId,FiscalYearId),
    CONSTRAINT CK_OrganizationDocumentSeries_Type CHECK(DocumentType='lab-request'),
    CONSTRAINT CK_OrganizationDocumentSeries_LastIssued CHECK(LastIssued BETWEEN 0 AND 999999),
    CONSTRAINT CK_OrganizationDocumentSeries_Prefix CHECK(LEN(Prefix) BETWEEN 1 AND 12
        AND DATALENGTH(Prefix)=LEN(Prefix)
        AND CONVERT(VARBINARY(12),TRANSLATE(Prefix COLLATE Latin1_General_100_BIN2,'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-',REPLICATE('x',37)))
            =CONVERT(VARBINARY(12),REPLICATE('x',LEN(Prefix)))
        AND (ASCII(LEFT(Prefix,1)) BETWEEN 65 AND 90 OR ASCII(LEFT(Prefix,1)) BETWEEN 48 AND 57))
);
