CREATE PROCEDURE dbo.sp_Organization_WorkContext
 @OrganizationId BIGINT,@ActorUserId INT,@Action VARCHAR(16),@Name NVARCHAR(MAX)=NULL,
 @BranchId BIGINT=NULL,@WorkCenterId BIGINT=NULL,@FiscalYearId BIGINT=NULL,@PeriodId BIGINT=NULL,
 @StartsOn DATE=NULL,@EndsOn DATE=NULL,@TargetUserId INT=NULL,@RequestId BIGINT=NULL,@DocumentDate DATE=NULL,@ExpectedVersion VARBINARY(MAX)=NULL
AS BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON; SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
 BEGIN TRY
 BEGIN TRANSACTION;
 DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@Admin BIT=0,@Target BIGINT;
 SELECT @Active=IsActive FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
 IF @Active IS NULL OR @Active=0 OR NOT EXISTS(SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId AND u.IsActive=1 WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1) SET @Status=1;
 IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='organizations.roles.manage') SET @Admin=1;
 IF @Status=0 AND (@Action IS NULL OR @Action NOT IN('read','assign','branch','center','year','period','close','reopen','grant','revoke')) SET @Status=4;
 IF @Status=0 AND @Action NOT IN('read','assign') AND @Admin=0 SET @Status=2;
 IF @Status=0 AND @Action IN('branch','center','year','period') AND (@Name IS NULL OR LEN(LTRIM(RTRIM(@Name)))=0 OR DATALENGTH(@Name)>200) SET @Status=4;
 IF @Status=0 AND @Action IN('year','period') AND (@StartsOn IS NULL OR @EndsOn IS NULL OR @StartsOn>@EndsOn) SET @Status=4;
 IF @Status=0
 BEGIN
   IF @Action='branch'
   BEGIN
     IF EXISTS(SELECT 1 FROM dbo.OrganizationBranches WHERE OrganizationId=@OrganizationId AND Name=@Name) SET @Status=6;
     ELSE BEGIN
       INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(@OrganizationId,@Name);
       SET @Target=CONVERT(BIGINT,SCOPE_IDENTITY());
       INSERT dbo.OrganizationBranchMembers VALUES(@OrganizationId,@Target,@ActorUserId);
     END;
   END
   ELSE IF @Action='center'
   BEGIN
     IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationBranches WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId) SET @Status=3;
     ELSE IF EXISTS(SELECT 1 FROM dbo.OrganizationWorkCenters WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND Name=@Name) SET @Status=6;
     ELSE BEGIN INSERT dbo.OrganizationWorkCenters(OrganizationId,BranchId,Name) VALUES(@OrganizationId,@BranchId,@Name); SET @Target=CONVERT(BIGINT,SCOPE_IDENTITY()); END;
   END
   ELSE IF @Action='year'
   BEGIN
     IF EXISTS(SELECT 1 FROM dbo.OrganizationFiscalYears WHERE OrganizationId=@OrganizationId AND (Name=@Name OR (StartsOn<=@EndsOn AND EndsOn>=@StartsOn))) SET @Status=6;
     ELSE BEGIN INSERT dbo.OrganizationFiscalYears(OrganizationId,Name,StartsOn,EndsOn) VALUES(@OrganizationId,@Name,@StartsOn,@EndsOn); SET @Target=CONVERT(BIGINT,SCOPE_IDENTITY()); END;
   END
   ELSE IF @Action='period'
   BEGIN
     IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationFiscalYears WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND StartsOn<=@StartsOn AND EndsOn>=@EndsOn) SET @Status=3;
     ELSE IF EXISTS(SELECT 1 FROM dbo.OrganizationFiscalPeriods WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND (Name=@Name OR (StartsOn<=@EndsOn AND EndsOn>=@StartsOn))) SET @Status=6;
     ELSE BEGIN INSERT dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,Name,StartsOn,EndsOn,IsClosed) VALUES(@OrganizationId,@FiscalYearId,@Name,@StartsOn,@EndsOn,0); SET @Target=CONVERT(BIGINT,SCOPE_IDENTITY()); END;
   END
   ELSE IF @Action IN('close','reopen')
   BEGIN
     UPDATE dbo.OrganizationFiscalPeriods SET IsClosed=CASE WHEN @Action='close' THEN 1 ELSE 0 END WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND PeriodId=@PeriodId AND IsClosed<>CASE WHEN @Action='close' THEN 1 ELSE 0 END;
     IF @@ROWCOUNT<>1 SET @Status=6;
     ELSE SET @Target=@PeriodId;
   END
   ELSE IF @Action IN('grant','revoke')
   BEGIN
     IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationBranches WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId)
      OR NOT EXISTS(SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId AND u.IsActive=1 WHERE m.OrganizationId=@OrganizationId AND m.UserId=@TargetUserId AND m.IsActive=1) SET @Status=3;
     ELSE IF @Action='grant'
     BEGIN
       IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND UserId=@TargetUserId)
         INSERT dbo.OrganizationBranchMembers VALUES(@OrganizationId,@BranchId,@TargetUserId);
       SET @Target=@BranchId;
     END
     ELSE BEGIN DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND UserId=@TargetUserId; SET @Target=@BranchId; END;
   END
   ELSE IF @Action='assign'
   BEGIN
     IF NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
        OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.write')
        OR NOT EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND UserId=@ActorUserId) SET @Status=2;
     ELSE IF @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8 OR @DocumentDate IS NULL SET @Status=4;
     ELSE IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationWorkCenters WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND WorkCenterId=@WorkCenterId)
      OR NOT EXISTS(SELECT 1 FROM dbo.OrganizationFiscalPeriods WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND PeriodId=@PeriodId AND @DocumentDate BETWEEN StartsOn AND EndsOn) SET @Status=3;
     ELSE IF EXISTS(SELECT 1 FROM dbo.OrganizationFiscalPeriods WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND PeriodId=@PeriodId AND IsClosed=1)
      OR EXISTS(SELECT 1 FROM dbo.LabRequestWorkContexts WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId) SET @Status=6;
     ELSE BEGIN
       UPDATE dbo.LabRequests SET UpdatedByUserId=@ActorUserId,UpdatedAtUtc=SYSUTCDATETIME() WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND State='draft' AND Version=@ExpectedVersion;
       IF @@ROWCOUNT<>1 SET @Status=6;
       ELSE BEGIN INSERT dbo.LabRequestWorkContexts VALUES(@OrganizationId,@RequestId,@BranchId,@WorkCenterId,@FiscalYearId,@PeriodId,@DocumentDate); SET @Target=@RequestId; END;
     END;
   END
   ELSE IF @Action<>'read' SET @Status=4;
 END;
 IF @Status=0 AND @Action<>'read'
 BEGIN
   INSERT dbo.OrganizationWorkContextAudit(OrganizationId,ActorUserId,Action,TargetId,TargetUserId,OccurredAtUtc) VALUES(@OrganizationId,@ActorUserId,@Action,@Target,CASE WHEN @Action IN ('grant','revoke') THEN @TargetUserId END,SYSUTCDATETIME());
 END;
 IF @Status=0
 BEGIN
  DECLARE @CanReadRequests BIT=0;
  IF EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read') SET @CanReadRequests=1;
  SET @Payload=(SELECT
    JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),b.BranchId) AS branchId,b.Name AS name,CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers m WHERE m.OrganizationId=b.OrganizationId AND m.BranchId=b.BranchId AND m.UserId=@ActorUserId) THEN 1 ELSE 0 END AS BIT) AS canUse
       FROM dbo.OrganizationBranches b WHERE b.OrganizationId=@OrganizationId AND (@Admin=1 OR EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers m WHERE m.OrganizationId=b.OrganizationId AND m.BranchId=b.BranchId AND m.UserId=@ActorUserId)) ORDER BY b.BranchId FOR JSON PATH),N'[]')) AS branches,
    JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),c.BranchId) AS branchId,CONVERT(VARCHAR(20),c.WorkCenterId) AS workCenterId,c.Name AS name FROM dbo.OrganizationWorkCenters c WHERE c.OrganizationId=@OrganizationId AND (@Admin=1 OR EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers m WHERE m.OrganizationId=c.OrganizationId AND m.BranchId=c.BranchId AND m.UserId=@ActorUserId)) ORDER BY c.WorkCenterId FOR JSON PATH),N'[]')) AS centers,
    JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),FiscalYearId) AS fiscalYearId,Name AS name,StartsOn AS startsOn,EndsOn AS endsOn FROM dbo.OrganizationFiscalYears WHERE OrganizationId=@OrganizationId ORDER BY StartsOn FOR JSON PATH),N'[]')) AS years,
    JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),FiscalYearId) AS fiscalYearId,CONVERT(VARCHAR(20),PeriodId) AS periodId,Name AS name,StartsOn AS startsOn,EndsOn AS endsOn,IsClosed AS isClosed FROM dbo.OrganizationFiscalPeriods WHERE OrganizationId=@OrganizationId ORDER BY StartsOn FOR JSON PATH),N'[]')) AS periods,
    JSON_QUERY(COALESCE((SELECT TOP(100) CONVERT(VARCHAR(20),r.RequestId) AS requestId,r.Subject AS subject,CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version FROM dbo.LabRequests r WHERE @CanReadRequests=1 AND r.OrganizationId=@OrganizationId AND r.State='draft' AND NOT EXISTS(SELECT 1 FROM dbo.LabRequestWorkContexts c WHERE c.OrganizationId=r.OrganizationId AND c.RequestId=r.RequestId) ORDER BY r.RequestId DESC FOR JSON PATH),N'[]')) AS drafts,
    JSON_QUERY(COALESCE((SELECT TOP(100) CONVERT(VARCHAR(20),c.RequestId) AS requestId,CONVERT(VARCHAR(20),c.BranchId) AS branchId,CONVERT(VARCHAR(20),c.WorkCenterId) AS workCenterId,CONVERT(VARCHAR(20),c.FiscalYearId) AS fiscalYearId,CONVERT(VARCHAR(20),c.PeriodId) AS periodId,c.DocumentDate AS documentDate FROM dbo.LabRequestWorkContexts c WHERE @CanReadRequests=1 AND c.OrganizationId=@OrganizationId AND EXISTS(SELECT 1 FROM dbo.OrganizationBranchMembers m WHERE m.OrganizationId=c.OrganizationId AND m.BranchId=c.BranchId AND m.UserId=@ActorUserId) ORDER BY c.RequestId DESC FOR JSON PATH),N'[]')) AS assignments
   FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
 END;
 IF @Status=0 COMMIT TRANSACTION; ELSE ROLLBACK TRANSACTION;
 SELECT @Status AS Status,@Payload AS Payload;
 END TRY BEGIN CATCH IF @@TRANCOUNT>0 ROLLBACK TRANSACTION; THROW; END CATCH;
END;
