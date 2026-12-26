CREATE PROCEDURE dbo.sp_LabRequest_Read
    @OrganizationId BIGINT, @ActorUserId INT, @RequestId BIGINT=NULL, @Page INT=1, @PageSize INT=20
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @AccessMask TINYINT=0;
        -- Same organizational serialization boundary as RBAC readers and mutations.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        )
            SET @Status=1;
        IF @Status=0
        BEGIN
            SELECT @AccessMask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
            IF @AccessMask=0 SET @Status=2;
        END;
        IF @Status=0 AND (@Page IS NULL OR @Page NOT BETWEEN 1 AND 1000000 OR @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 100
            OR (@RequestId IS NOT NULL AND @RequestId<=0)) SET @Status=4;

        IF @Status=0 AND @RequestId IS NOT NULL
        BEGIN
            DECLARE @CanWrite BIT=0,@CanDecide BIT=0,@CanExecute BIT=0;
            SELECT @CanWrite=ISNULL(MAX(CASE WHEN PermissionCode='requests.write' THEN 1 ELSE 0 END),0),
                @CanDecide=ISNULL(MAX(CASE WHEN PermissionCode='requests.approve' THEN 1 ELSE 0 END),0),
                @CanExecute=ISNULL(MAX(CASE WHEN PermissionCode='requests.execute' THEN 1 ELSE 0 END),0)
            FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId);
            IF NOT EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND ((@AccessMask & 2)=2 OR CreatedByUserId=@ActorUserId))
                SET @Status=3;
            ELSE SET @Payload=(
                SELECT CONVERT(VARCHAR(20),r.OrganizationId) AS organizationId,
                    CONVERT(VARCHAR(20),r.RequestId) AS requestId, r.Subject AS subject, CASE WHEN (@AccessMask & 4)=4 THEN r.Notes ELSE NULL END AS notes,
                    r.State AS state, CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version,
                    (SELECT n.DocumentNumber FROM dbo.LabRequestNumbers n WHERE n.OrganizationId=r.OrganizationId AND n.RequestId=r.RequestId) AS documentNumber,
                    CONVERT(VARCHAR(33),r.CreatedAtUtc,126)+'Z' AS createdAtUtc,
                    CONVERT(VARCHAR(33),r.UpdatedAtUtc,126)+'Z' AS updatedAtUtc,
                    JSON_QUERY(CASE WHEN (@AccessMask & 4)=4 THEN dbo.fn_LabRequest_CustomValuesJson(r.OrganizationId,r.RequestId) END) AS customFields,
                    CAST(CASE WHEN (@AccessMask & 2)=2 AND @CanWrite=1 AND r.State='draft'
                        AND dbo.fn_LabRequest_RequiredCustomValuesComplete(r.OrganizationId,r.RequestId)=1
                        AND dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=0
                        AND dbo.fn_LabRequest_PricingComplete(r.OrganizationId,r.RequestId)=1 THEN 1 ELSE 0 END AS BIT) AS canSubmit,
                    CAST(CASE WHEN (@AccessMask & 2)=2 AND @CanDecide=1 AND r.State='submitted'
                        AND r.CreatedByUserId<>@ActorUserId AND COALESCE(r.SubmittedByUserId,r.UpdatedByUserId)<>@ActorUserId
                        AND dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=0
                        AND dbo.fn_LabRequest_PricingComplete(r.OrganizationId,r.RequestId)=1
                        THEN 1 ELSE 0 END AS BIT) AS canApprove,
                    CAST(CASE WHEN (@AccessMask & 2)=2 AND @CanDecide=1 AND r.State='submitted'
                        AND r.CreatedByUserId<>@ActorUserId AND COALESCE(r.SubmittedByUserId,r.UpdatedByUserId)<>@ActorUserId
                        AND dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=0
                        AND dbo.fn_LabRequest_PricingComplete(r.OrganizationId,r.RequestId)=1
                        THEN 1 ELSE 0 END AS BIT) AS canReject,
                    CAST(CASE WHEN (@AccessMask & 2)=2 AND @CanExecute=1 AND r.State='approved'
                        AND dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=0
                        AND dbo.fn_LabRequest_PricingComplete(r.OrganizationId,r.RequestId)=1 THEN 1 ELSE 0 END AS BIT) AS canExecute,
                    JSON_QUERY(CASE WHEN r.CurrencyCode IS NOT NULL AND (@AccessMask & 4)=4 THEN
                        (SELECT r.CurrencyCode currency, CONVERT(VARCHAR(20),(SELECT SUM(CONVERT(DECIMAL(38,0),l.LineTotalMinor))
                            FROM dbo.LabRequestLines l WHERE l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId)) totalMinor,
                            JSON_QUERY((SELECT CONVERT(VARCHAR(20),l.QuantityMilli) quantityMilli,
                                CONVERT(VARCHAR(20),l.UnitPriceMinor) unitPriceMinor, CONVERT(VARCHAR(20),l.LineTotalMinor) lineTotalMinor
                                FROM dbo.LabRequestLines l WHERE l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId
                                ORDER BY l.LineNumber FOR JSON PATH)) lines
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) END) AS pricing,
                    JSON_QUERY(COALESCE((SELECT l.LineNumber AS lineNumber, l.[Text] AS [text]
                        FROM dbo.LabRequestLines l WHERE l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId
                        ORDER BY l.LineNumber FOR JSON PATH),N'[]')) AS lines
                FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId AND r.RequestId=@RequestId AND ((@AccessMask & 2)=2 OR r.CreatedByUserId=@ActorUserId)
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER);
        END
        ELSE IF @Status=0
        BEGIN
            DECLARE @TotalCount BIGINT=(SELECT COUNT_BIG(*) FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND ((@AccessMask & 2)=2 OR CreatedByUserId=@ActorUserId));
            SET @Payload=(SELECT @TotalCount AS totalCount, @Page AS page, @PageSize AS pageSize,
                JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),r.OrganizationId) AS organizationId,
                    CONVERT(VARCHAR(20),r.RequestId) AS requestId, r.Subject AS subject, r.State AS state,
                    CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version,
                    CONVERT(VARCHAR(33),r.CreatedAtUtc,126)+'Z' AS createdAtUtc,
                    CONVERT(VARCHAR(33),r.UpdatedAtUtc,126)+'Z' AS updatedAtUtc
                    FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId AND ((@AccessMask & 2)=2 OR r.CreatedByUserId=@ActorUserId)
                    ORDER BY r.RequestId DESC OFFSET (CONVERT(BIGINT,@Page)-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY
                    FOR JSON PATH),N'[]')) AS items
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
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
