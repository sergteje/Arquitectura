-- Caller holds the organization's UPDLOCK/HOLDLOCK; legacy requests remain unscoped.
CREATE FUNCTION dbo.fn_LabRequestWorkContextStatus(@OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT)
RETURNS INT
AS BEGIN
 IF EXISTS(SELECT 1 FROM dbo.LabRequestWorkContexts c WHERE c.OrganizationId=@OrganizationId AND c.RequestId=@RequestId
     AND NOT EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers m WHERE m.OrganizationId=c.OrganizationId AND m.BranchId=c.BranchId AND m.UserId=@ActorUserId))
   RETURN 2;
 IF EXISTS(SELECT 1 FROM dbo.LabRequestWorkContexts c JOIN dbo.OrganizationFiscalPeriods p ON p.OrganizationId=c.OrganizationId AND p.FiscalYearId=c.FiscalYearId AND p.PeriodId=c.PeriodId
     WHERE c.OrganizationId=@OrganizationId AND c.RequestId=@RequestId AND (p.IsClosed=1 OR c.DocumentDate NOT BETWEEN p.StartsOn AND p.EndsOn))
   RETURN 6;
 RETURN 0;
END;
