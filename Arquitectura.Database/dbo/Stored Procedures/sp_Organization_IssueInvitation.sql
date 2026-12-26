CREATE PROCEDURE dbo.sp_Organization_IssueInvitation
    @OrganizationId BIGINT, @ActorUserId INT, @TargetUserId INT,
    @RoleIds NVARCHAR(MAX), @TokenHash BINARY(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @NowUtc DATETIME2;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        DECLARE @ActorPermissions TABLE(Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @ActorPermissions SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId);
            IF NOT EXISTS(SELECT 1 FROM @ActorPermissions WHERE Code='organizations.members.manage') SET @Status=2;
        END;

        IF @Status=0 AND (@TargetUserId IS NULL OR @TargetUserId<=0 OR @RoleIds IS NULL
            OR ISJSON(@RoleIds, ARRAY)<>1 OR @TokenHash IS NULL) SET @Status=4;
        IF @Status=0 AND ((SELECT COUNT(*) FROM OPENJSON(@RoleIds))>32 OR EXISTS (
            SELECT 1 FROM OPENJSON(@RoleIds) WHERE [type]<>1 OR TRY_CONVERT(BIGINT,[value]) IS NULL
                OR TRY_CONVERT(BIGINT,[value])<=0 OR CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,[value]))<>[value]
                OR DATALENGTH([value])<>2*LEN([value]))) SET @Status=4;
        DECLARE @RequestedRoles TABLE(Id BIGINT PRIMARY KEY);
        IF @Status=0
        BEGIN
            INSERT @RequestedRoles SELECT DISTINCT CONVERT(BIGINT,[value]) FROM OPENJSON(@RoleIds);
            IF EXISTS(SELECT Id FROM @RequestedRoles EXCEPT
                SELECT RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=@OrganizationId) SET @Status=3;
        END;
        IF @Status=0 AND EXISTS(
            SELECT rp.PermissionCode FROM dbo.OrganizationRolePermissions rp JOIN @RequestedRoles r ON r.Id=rp.RoleId
                WHERE rp.OrganizationId=@OrganizationId EXCEPT SELECT Code FROM @ActorPermissions)
            SET @Status=2;
        -- Existing members (including inactive) use the explicit member administration API instead.
        -- Existing/nonexistent/inactive target accounts are indistinguishable at issuance.
        IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.OrganizationMemberships
            WHERE OrganizationId=@OrganizationId AND UserId=@TargetUserId) SET @Status=8;
        IF @Status=0 AND dbo.fn_OrganizationHasAdministrator(@OrganizationId)=0 SET @Status=5;
        IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.OrganizationInvitations WHERE OrganizationId=@OrganizationId AND TokenHash=@TokenHash)
            SET @Status=4; -- no duplicate-key exception containing a secret digest
        IF @Status=0
        BEGIN
            DECLARE @InvitationId BIGINT, @Expiry DATETIME2;
            -- Private, exact-ID eligibility snapshot only; no global account information enters the response.
            DECLARE @TargetEligible BIT=CASE WHEN EXISTS(SELECT 1 FROM dbo.Users WHERE Id=@TargetUserId AND IsActive=1) THEN 1 ELSE 0 END;
            -- Do not spend the invitation's validity waiting on the eligibility/authority reads.
            SET @NowUtc=SYSUTCDATETIME();
            SET @Expiry=DATEADD(HOUR,24,@NowUtc);
            INSERT dbo.OrganizationInvitations(OrganizationId,IssuerUserId,TargetUserId,TargetEligibleAtIssue,TokenHash,CreatedAtUtc,ExpiresAtUtc)
                VALUES(@OrganizationId,@ActorUserId,@TargetUserId,@TargetEligible,@TokenHash,@NowUtc,@Expiry);
            SET @InvitationId=CONVERT(BIGINT,SCOPE_IDENTITY());
            INSERT dbo.OrganizationInvitationRoles(OrganizationId,InvitationId,RoleId)
                SELECT @OrganizationId,@InvitationId,Id FROM @RequestedRoles;
            INSERT dbo.OrganizationInvitationPermissions(OrganizationId,InvitationId,RoleId,PermissionCode)
                SELECT @OrganizationId,@InvitationId,rp.RoleId,rp.PermissionCode
                FROM dbo.OrganizationRolePermissions rp JOIN @RequestedRoles r ON r.Id=rp.RoleId
                WHERE rp.OrganizationId=@OrganizationId;
            INSERT dbo.OrganizationRbacAudit(OrganizationId,ActorUserId,ActionCode,TargetId)
                VALUES(@OrganizationId,@ActorUserId,'invitation.create',@InvitationId);
            SET @Payload=(SELECT CONVERT(VARCHAR(20),@InvitationId) AS invitationId,
                CONVERT(VARCHAR(33),@Expiry,126)+'Z' AS expiresAtUtc FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        END;

        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status, @Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
