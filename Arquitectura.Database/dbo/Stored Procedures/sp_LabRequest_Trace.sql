CREATE PROCEDURE dbo.sp_LabRequest_Trace
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT,
    @Operation VARCHAR(32)='read',@OtherId BIGINT=NULL,@Kind VARCHAR(32)=NULL,
    @ExpectedVersion BINARY(8)=NULL,@OtherVersion BINARY(8)=NULL,
    @DocumentId UNIQUEIDENTIFIER=NULL,@StorageScope UNIQUEIDENTIFIER=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX),@Active BIT,@Mask TINYINT=0,
          @Current BINARY(8),@OtherCurrent BINARY(8),@CanWrite BIT=0,@CanReadDocs BIT=0,@CanWriteDocs BIT=0,
          @ContextStatus INT=0,
          @Earlier BIGINT,@Later BIGINT,@DocRequest BIGINT,@DocId UNIQUEIDENTIFIER,@DocNow DATETIMEOFFSET(7);
        SELECT @Active=IsActive FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
           SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
           WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        ) SET @Status=1;
        IF @Status=0
        BEGIN
            SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
            IF @Mask=0 SET @Status=2;
            IF (@Mask & 6)=6 AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.write') SET @CanWrite=1;
            IF (@Mask & 2)=2 AND @StorageScope IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='documents.read') SET @CanReadDocs=1;
            IF @CanReadDocs=1 AND @CanWrite=1 AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='documents.write') SET @CanWriteDocs=1;
        END;
        IF @Status=0 AND (@RequestId IS NULL OR @RequestId<=0 OR @Operation IS NULL OR @Operation NOT IN('read','link','attach')) SET @Status=4;
        IF @Status=0
        BEGIN
            SELECT @Current=Version FROM dbo.LabRequests WITH(UPDLOCK,HOLDLOCK)
             WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND ((@Mask & 2)=2 OR CreatedByUserId=@ActorUserId);
            IF @Current IS NULL SET @Status=3;
            ELSE SET @ContextStatus=dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId);
        END;
        IF @Status=0 AND @Operation<>'read'
        BEGIN
            -- Role permission remains independent of context; preserve organization-level reads.
            IF @CanWrite=0 OR (@Operation='attach' AND @CanWriteDocs=0) SET @Status=2;
            ELSE IF @ExpectedVersion IS NULL SET @Status=4;
            ELSE IF @ContextStatus<>0 SET @Status=@ContextStatus;
            ELSE IF @Current<>@ExpectedVersion SET @Status=6;
        END;
        IF @Status=0 AND @Operation='link'
        BEGIN
            IF @OtherId IS NULL OR @OtherId<=0 OR @OtherId=@RequestId OR @OtherVersion IS NULL OR @Kind IS NULL OR @Kind COLLATE Latin1_General_100_BIN2 NOT IN('related','predecessor','replacement') SET @Status=4;
            ELSE
            BEGIN
                SELECT @OtherCurrent=Version FROM dbo.LabRequests WITH(UPDLOCK,HOLDLOCK) WHERE OrganizationId=@OrganizationId AND RequestId=@OtherId;
                IF @OtherCurrent IS NULL SET @Status=3;
                ELSE SET @Status=dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@OtherId);
                IF @Status=0 AND @OtherCurrent<>@OtherVersion SET @Status=6;
                IF @Status=0
                BEGIN
                    SELECT @Earlier=CASE WHEN @RequestId<@OtherId THEN @RequestId ELSE @OtherId END,
                           @Later=CASE WHEN @RequestId<@OtherId THEN @OtherId ELSE @RequestId END;
                    IF NOT EXISTS(SELECT 1 FROM dbo.LabRequestLinks WHERE OrganizationId=@OrganizationId AND EarlierRequestId=@Earlier AND LaterRequestId=@Later AND Kind=@Kind)
                    BEGIN
                        IF EXISTS(SELECT 1 FROM dbo.LabRequestLinks WHERE OrganizationId=@OrganizationId AND (EarlierRequestId=@Earlier OR LaterRequestId=@Earlier) GROUP BY OrganizationId HAVING COUNT(*)>=50)
                           OR EXISTS(SELECT 1 FROM dbo.LabRequestLinks WHERE OrganizationId=@OrganizationId AND (EarlierRequestId=@Later OR LaterRequestId=@Later) GROUP BY OrganizationId HAVING COUNT(*)>=50) SET @Status=6;
                        ELSE INSERT dbo.LabRequestLinks VALUES(@OrganizationId,@Earlier,@Later,@Kind,
                            CASE WHEN @Earlier=@RequestId THEN @Current ELSE @OtherCurrent END,
                            CASE WHEN @Earlier=@RequestId THEN @OtherCurrent ELSE @Current END,@ActorUserId,SYSUTCDATETIME());
                    END;
                END;
            END;
        END;
        IF @Status=0 AND @Operation='attach'
        BEGIN
            SELECT @DocId=Id,@DocRequest=SourceRequestId FROM dbo.PrivateDocuments WITH(UPDLOCK,HOLDLOCK)
              WHERE Id=@DocumentId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId AND StorageScope=@StorageScope ;
            SET @DocNow=SYSUTCDATETIME();
            IF @DocId IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.PrivateDocuments WHERE Id=@DocId AND State=1 AND ExpiresAt>@DocNow) SET @Status=3;
            ELSE IF @DocRequest IS NOT NULL AND @DocRequest<>@RequestId SET @Status=6;
            ELSE IF @DocRequest IS NULL
            BEGIN
                IF (SELECT COUNT(*) FROM dbo.PrivateDocuments WHERE OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId AND SourceRequestId=@RequestId AND State=1 AND ExpiresAt>SYSUTCDATETIME())>=50 SET @Status=6;
                ELSE UPDATE dbo.PrivateDocuments SET SourceRequestId=@RequestId,SourceVersion=@Current WHERE Id=@DocId;
            END;
        END;
        IF @Status=0
        BEGIN
            SET @Payload=(SELECT CONVERT(VARCHAR(16),@Current,2) AS version,CONVERT(BIT,CASE WHEN @ContextStatus=0 THEN @CanWrite ELSE 0 END) AS canLink,
                CONVERT(BIT,CASE WHEN @ContextStatus=0 THEN @CanWriteDocs ELSE 0 END) AS canAttach,
                JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),r.RequestId) AS requestId,r.Subject AS subject,r.State AS state,l.Kind AS kind,
                    CONVERT(BIT,CASE WHEN l.EarlierRequestId=@RequestId THEN 1 ELSE 0 END) AS isEarlier,
                    CONVERT(VARCHAR(16),CASE WHEN l.EarlierRequestId=@RequestId THEN l.EarlierVersion ELSE l.LaterVersion END,2) AS linkedVersion,
                    CONVERT(VARCHAR(16),CASE WHEN l.EarlierRequestId=@RequestId THEN l.LaterVersion ELSE l.EarlierVersion END,2) AS otherLinkedVersion,
                    CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS currentVersion,
                    CONVERT(VARCHAR(33),l.LinkedAtUtc,126)+'Z' AS linkedAtUtc
                    FROM dbo.LabRequestLinks l JOIN dbo.LabRequests r ON r.OrganizationId=l.OrganizationId
                     AND r.RequestId=CASE WHEN l.EarlierRequestId=@RequestId THEN l.LaterRequestId ELSE l.EarlierRequestId END
                    WHERE l.OrganizationId=@OrganizationId AND (l.EarlierRequestId=@RequestId OR l.LaterRequestId=@RequestId)
                      AND ((@Mask & 2)=2 OR r.CreatedByUserId=@ActorUserId)
                    ORDER BY r.RequestId,l.Kind FOR JSON PATH),N'[]')) AS links,
                JSON_QUERY(COALESCE((SELECT TOP(50) CONVERT(VARCHAR(16),CurrentVersion,2) AS version,CurrentState AS state,
                    CurrentLineCount AS lineCount,CONVERT(VARCHAR(33),OccurredAtUtc,126)+'Z' AS occurredAtUtc
                    FROM dbo.LabRequestAudit WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId
                    ORDER BY AuditId DESC FOR JSON PATH),N'[]')) AS versions,
                JSON_QUERY(COALESCE((SELECT TOP(50) Id AS id,FileName AS fileName,ContentType AS contentType,SizeBytes AS sizeBytes,
                    CONVERT(VARCHAR(16),SourceVersion,2) AS sourceVersion,ExpiresAt AS expiresAt
                    FROM dbo.PrivateDocuments WHERE @CanReadDocs=1 AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId AND StorageScope=@StorageScope
                    AND SourceRequestId=@RequestId AND State=1 AND ExpiresAt>SYSUTCDATETIME() ORDER BY CreatedAt DESC,Id FOR JSON PATH),N'[]')) AS attachments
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
