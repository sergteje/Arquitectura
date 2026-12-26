CREATE PROCEDURE dbo.sp_LabRequest_ListAudit
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT=NULL,@FilterActorUserId INT=NULL,
    @Action NVARCHAR(MAX)=NULL,@Page INT=1,@PageSize INT=20
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@Mask TINYINT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        IF @Status=0
        BEGIN
            SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
            IF @Mask=0 OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                WHERE PermissionCode='requests.audit.read') SET @Status=2;
        END;
        IF @Status=0 AND (@RequestId<=0 OR @FilterActorUserId<=0 OR @Page IS NULL OR @Page NOT BETWEEN 1 AND 1000000
            OR @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 50 OR (@Action IS NOT NULL AND
                (DATALENGTH(@Action)<>2*LEN(@Action) OR @Action COLLATE Latin1_General_100_BIN2 NOT IN
                    ('created','updated','submitted','approved','rejected','executed')))) SET @Status=4;
        IF @Status=0
        BEGIN
            DECLARE @Total BIGINT=(SELECT COUNT_BIG(*) FROM dbo.LabRequestAudit a JOIN dbo.LabRequests r
                ON a.OrganizationId=r.OrganizationId AND a.RequestId=r.RequestId
                WHERE a.OrganizationId=@OrganizationId AND ((@Mask & 2)=2 OR r.CreatedByUserId=@ActorUserId)
                AND (@RequestId IS NULL OR a.RequestId=@RequestId) AND (@FilterActorUserId IS NULL OR a.ActorUserId=@FilterActorUserId)
                AND (@Action IS NULL OR a.ChangeType=@Action));
            SET @Payload=(SELECT @Total AS totalCount,@Page AS page,@PageSize AS pageSize,
                JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),a.AuditId) AS auditId,CONVERT(VARCHAR(20),a.RequestId) AS requestId,
                    a.ActorUserId AS actorUserId,a.ChangeType AS action,a.PreviousState AS previousState,a.CurrentState AS state,
                    CASE WHEN a.PreviousState IS NULL THEN NULL ELSE a.PreviousLineCount END AS previousLineCount,
                    a.CurrentLineCount AS lineCount,CONVERT(VARCHAR(33),a.OccurredAtUtc,126)+'Z' AS occurredAtUtc
                    FROM dbo.LabRequestAudit a JOIN dbo.LabRequests r ON a.OrganizationId=r.OrganizationId AND a.RequestId=r.RequestId
                    WHERE a.OrganizationId=@OrganizationId AND ((@Mask & 2)=2 OR r.CreatedByUserId=@ActorUserId)
                    AND (@RequestId IS NULL OR a.RequestId=@RequestId) AND (@FilterActorUserId IS NULL OR a.ActorUserId=@FilterActorUserId)
                    AND (@Action IS NULL OR a.ChangeType=@Action)
                    ORDER BY a.AuditId DESC OFFSET (CONVERT(BIGINT,@Page)-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
                    FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) AS items FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
        END;
        COMMIT TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
