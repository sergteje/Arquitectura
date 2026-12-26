CREATE PROCEDURE dbo.sp_LabRequest_History
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT,@Page INT=1,@PageSize INT=20
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@AccessMask TINYINT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        ) SET @Status=1;
        IF @Status=0
        BEGIN
            SELECT @AccessMask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
            IF @AccessMask=0 SET @Status=2;
        END;
        IF @Status=0 AND (@RequestId IS NULL OR @RequestId<=0 OR @Page IS NULL OR @Page NOT BETWEEN 1 AND 1000000
            OR @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 50) SET @Status=4;
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.LabRequests
            WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND ((@AccessMask & 2)=2 OR CreatedByUserId=@ActorUserId))
            SET @Status=3;

        IF @Status=0
        BEGIN
            DECLARE @TotalCount BIGINT=(SELECT COUNT_BIG(*) FROM dbo.LabRequestAudit
                WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId);
            -- Only safe state/action/UTC projection. No actor, rowversion, correlation, body or
            -- raw audit identifier. Order by persisted monotonic AuditId to break timestamp ties.
            SET @Payload=(SELECT @TotalCount AS totalCount,@Page AS page,@PageSize AS pageSize,
                JSON_QUERY(COALESCE((SELECT ChangeType AS action,PreviousState AS previousState,CurrentState AS state,
                    CONVERT(VARCHAR(33),OccurredAtUtc,126)+'Z' AS occurredAtUtc
                    FROM dbo.LabRequestAudit WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId
                    ORDER BY AuditId DESC OFFSET (CONVERT(BIGINT,@Page)-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
                    FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) AS items
                FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
        END;
        COMMIT TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
