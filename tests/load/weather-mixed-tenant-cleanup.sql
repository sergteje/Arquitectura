-- SQLCMD -v RequireReceipt=1 on successful k6 run, 0 to clean an unsuccessful run.
-- The request/receipt/audit counts are validated before deleting only this exact fixture.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Require VARCHAR(1)='$(RequireReceipt)';
IF @Require NOT IN ('0','1') THROW 51000,'RequireReceipt must be 0 or 1.',1;
DECLARE @Org BIGINT=9007199254740993,@Actor INT,@Role BIGINT,@Lock BIGINT,@Requests INT,@Submits INT,@Receipts INT,@Submitted INT;
IF DB_NAME()<>N'Arquitectura' OR NOT EXISTS(SELECT 1 FROM dbo.Organizations WHERE Id=@Org AND Name=N'K6 allowed')
    THROW 51000,'Mixed disposable organization missing.',1;
IF (SELECT COUNT(*) FROM dbo.OrganizationMemberships WHERE OrganizationId=@Org AND IsActive=1)<>1
    THROW 51000,'Mixed disposable member is not unique.',1;
SELECT @Actor=UserId FROM dbo.OrganizationMemberships WHERE OrganizationId=@Org AND IsActive=1;
IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE Id=@Actor AND Email LIKE N'k6-%@example.invalid')
    THROW 51000,'Mixed disposable identity missing.',1;
DECLARE @Owned TABLE(RequestId BIGINT PRIMARY KEY);
BEGIN TRANSACTION;
-- Same organization/outbox lock order as the disposable E2E cleanup. A receiver must not
-- insert a receipt/notification while its synthetic source is being removed.
SELECT @Lock=COUNT_BIG(*) FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@Org;
INSERT @Owned SELECT RequestId FROM dbo.LabRequests WHERE OrganizationId=@Org AND CreatedByUserId=@Actor AND Subject=N'k6-mixed-idempotency';
SELECT @Lock=COUNT_BIG(*) FROM dbo.LabRequestOutbox o WITH(UPDLOCK,HOLDLOCK)
    JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId
    JOIN @Owned r ON r.RequestId=a.RequestId WHERE a.OrganizationId=@Org;
SELECT @Requests=COUNT(*) FROM @Owned;
SELECT @Submitted=COUNT(*) FROM dbo.LabRequests r JOIN @Owned o ON r.RequestId=o.RequestId WHERE r.OrganizationId=@Org AND r.State='submitted';
SELECT @Submits=COUNT(*) FROM dbo.LabRequestAudit a JOIN @Owned r ON r.RequestId=a.RequestId WHERE a.OrganizationId=@Org AND a.ChangeType='submitted';
SELECT @Receipts=COUNT(*) FROM dbo.LabRequestCommandReceipts c JOIN @Owned r ON r.RequestId=c.RequestId
    WHERE c.OrganizationId=@Org AND c.ActorUserId=@Actor AND c.Operation='submit' AND c.IdempotencyKey='k6-mixed-idempotency-v1';
DELETE n FROM dbo.OrganizationNotifications n JOIN @Owned r ON r.RequestId=n.RequestId WHERE n.OrganizationId=@Org;
DELETE n FROM dbo.OrganizationNotificationReceipts n JOIN @Owned r ON r.RequestId=n.RequestId WHERE n.OrganizationId=@Org;
DELETE o FROM dbo.LabRequestOutboxReceipts o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId JOIN @Owned r ON r.RequestId=a.RequestId WHERE a.OrganizationId=@Org;
DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId JOIN @Owned r ON r.RequestId=a.RequestId WHERE a.OrganizationId=@Org;
DELETE a FROM dbo.LabRequestAudit a JOIN @Owned r ON r.RequestId=a.RequestId WHERE a.OrganizationId=@Org;
DELETE c FROM dbo.LabRequestCommandReceipts c JOIN @Owned r ON r.RequestId=c.RequestId WHERE c.OrganizationId=@Org;
DELETE l FROM dbo.LabRequestLines l JOIN @Owned r ON r.RequestId=l.RequestId WHERE l.OrganizationId=@Org;
DELETE r FROM dbo.LabRequests r JOIN @Owned o ON o.RequestId=r.RequestId WHERE r.OrganizationId=@Org;
SELECT @Role=RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=@Org AND Name=N'K6 mixed idempotency';
IF @Role IS NOT NULL
BEGIN
    DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=@Org AND RoleId=@Role AND UserId=@Actor;
    DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=@Org AND RoleId=@Role;
    DELETE dbo.OrganizationRoles WHERE OrganizationId=@Org AND RoleId=@Role;
END;
COMMIT TRANSACTION;
SELECT @Requests AS exact_fixture_requests,@Submitted AS submitted_requests,@Submits AS submitted_events,@Receipts AS submit_receipts;
IF EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@Org AND CreatedByUserId=@Actor AND Subject=N'k6-mixed-idempotency')
    THROW 51000,'Mixed fixture cleanup incomplete.',1;
IF @Require='1' AND (@Requests<>1 OR @Submitted<>1 OR @Submits<>1 OR @Receipts<>1)
    THROW 51000,'Expected exactly one submitted request, event and same-key receipt.',1;
GO
