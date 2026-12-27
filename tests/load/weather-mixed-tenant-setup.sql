-- Only executed by the disposable k6 mixed manual workflow after the exact common fixture exists.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Org BIGINT=9007199254740993,@Actor INT,@Role BIGINT;
IF DB_NAME()<>N'Arquitectura' OR NOT EXISTS(SELECT 1 FROM dbo.Organizations WHERE Id=@Org AND Name=N'K6 allowed' AND IsActive=1)
    THROW 51000,'Mixed disposable organization missing.',1;
IF (SELECT COUNT(*) FROM dbo.OrganizationMemberships WHERE OrganizationId=@Org AND IsActive=1)<>1
    THROW 51000,'Mixed disposable member is not unique.',1;
SELECT @Actor=UserId FROM dbo.OrganizationMemberships WHERE OrganizationId=@Org AND IsActive=1;
IF NOT EXISTS(SELECT 1 FROM dbo.Users WHERE Id=@Actor AND Email LIKE N'k6-%@example.invalid')
    THROW 51000,'Mixed disposable identity missing.',1;
IF EXISTS(SELECT 1 FROM dbo.OrganizationRoles WHERE OrganizationId=@Org AND Name=N'K6 mixed idempotency')
    OR EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@Org)
    THROW 51000,'Mixed fixture must start clean.',1;
BEGIN TRANSACTION;
INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (@Org,N'K6 mixed idempotency');
SET @Role=CONVERT(BIGINT,SCOPE_IDENTITY());
INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
VALUES (@Org,@Role,'requests.read'),(@Org,@Role,'requests.write'),(@Org,@Role,'requests.notes.read');
INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) VALUES (@Org,@Actor,@Role);
COMMIT TRANSACTION;
GO
