CREATE TABLE dbo.LabRequestWorkContexts (
 OrganizationId BIGINT NOT NULL, RequestId BIGINT NOT NULL, BranchId BIGINT NOT NULL, WorkCenterId BIGINT NOT NULL, FiscalYearId BIGINT NOT NULL, PeriodId BIGINT NOT NULL, DocumentDate DATE NOT NULL,
 CONSTRAINT PK_LabRequestWorkContexts PRIMARY KEY(OrganizationId,RequestId),
 CONSTRAINT UQ_LabRequestWorkContexts_Year UNIQUE(OrganizationId,RequestId,FiscalYearId),
 CONSTRAINT FK_LabRequestWorkContexts_Request FOREIGN KEY(OrganizationId,RequestId) REFERENCES dbo.LabRequests(OrganizationId,RequestId),
 CONSTRAINT FK_LabRequestWorkContexts_Center FOREIGN KEY(OrganizationId,BranchId,WorkCenterId) REFERENCES dbo.OrganizationWorkCenters(OrganizationId,BranchId,WorkCenterId),
 CONSTRAINT FK_LabRequestWorkContexts_Period FOREIGN KEY(OrganizationId,FiscalYearId,PeriodId) REFERENCES dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,PeriodId)
);
