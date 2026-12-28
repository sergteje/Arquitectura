CREATE PROCEDURE dbo.sp_PdfReport_Claim
    @StorageScope UNIQUEIDENTIFIER, @Id UNIQUEIDENTIFIER, @ExecutionId UNIQUEIDENTIFIER, @DocumentId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    DECLARE @OrganizationId BIGINT;
    SELECT @OrganizationId=OrganizationId FROM dbo.PdfReportJobs WHERE Id=@Id AND StorageScope=@StorageScope;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@OwnerUserId INT,@RequestId BIGINT,@SourceVersion BINARY(8),@Locale VARCHAR(5),
            @State VARCHAR(16),@Attempts INT,@LeaseUntil DATETIMEOFFSET(7),@ExpiresAt DATETIMEOFFSET(7),
            @PreviousDocument UNIQUEIDENTIFIER,@ErrorCode VARCHAR(64),@Now DATETIMEOFFSET(7),@TraceParent VARCHAR(55);
        DECLARE @Claim TABLE (OrganizationId BIGINT,OwnerUserId INT,RequestId BIGINT,SourceVersion BINARY(8),
            Locale VARCHAR(5),DocumentId UNIQUEIDENTIFIER,TraceParent VARCHAR(55));
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        SELECT @OwnerUserId=OwnerUserId,@RequestId=RequestId,@SourceVersion=SourceVersion,@Locale=Locale,
            @State=State,@Attempts=AttemptCount,@LeaseUntil=LeaseUntil,@ExpiresAt=ExpiresAt,@PreviousDocument=DocumentId,@TraceParent=TraceParent
            FROM dbo.PdfReportJobs WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId;
        -- Time must be taken after the organization and actual job locks, never before waiting.
        SET @Now=SYSUTCDATETIME();
        IF @ExpiresAt>@Now AND (@State='Pending' OR (@State='Running' AND @LeaseUntil<=@Now))
        BEGIN
            IF @PreviousDocument IS NOT NULL
                UPDATE dbo.PrivateDocuments SET State=2 WHERE Id=@PreviousDocument AND State=0
                    AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId;
            IF @Attempts>=3 SET @ErrorCode='PDF_JOB_EXHAUSTED';
            ELSE IF @Active IS NULL OR @Active=0
                OR NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='requests.read')
                OR NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.write')
                SET @ErrorCode='PDF_JOB_NOT_AVAILABLE';
            ELSE IF NOT EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId
                AND RequestId=@RequestId AND Version=@SourceVersion) SET @ErrorCode='PDF_SOURCE_CHANGED';
            -- Same document quota and organization serialization lock as sp_Document_Reserve.
            ELSE IF (SELECT COUNT_BIG(*) FROM dbo.PrivateDocuments WHERE OrganizationId=@OrganizationId)>=100
                OR (SELECT COUNT_BIG(*) FROM dbo.PrivateDocuments WHERE OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId)>=20
                SET @ErrorCode='DOCUMENT_QUOTA';

            -- Permission, source and quota reads can also wait. Recheck expiry with a fresh
            -- clock immediately before allocating a new lease and its pending file.
            SET @Now=SYSUTCDATETIME();
            IF @ExpiresAt>@Now
            BEGIN
                IF @ErrorCode IS NOT NULL
                    UPDATE dbo.PdfReportJobs SET State='Failed',ErrorCode=@ErrorCode,ExecutionId=NULL,LeaseUntil=NULL,DocumentId=NULL WHERE Id=@Id;
                ELSE
                BEGIN
                    DECLARE @FileName NVARCHAR(120)=CASE WHEN @Locale='es-ES' THEN N'solicitud-' ELSE N'request-' END
                        + CONVERT(NVARCHAR(20),@RequestId) + N'.pdf';
                    INSERT dbo.PrivateDocuments(Id,StorageScope,OrganizationId,OwnerUserId,SourceRequestId,SourceVersion,
                        FileName,ContentType,State,CreatedAt,ExpiresAt)
                        VALUES(@DocumentId,@StorageScope,@OrganizationId,@OwnerUserId,@RequestId,@SourceVersion,
                            @FileName,'application/pdf',0,@Now,DATEADD(MINUTE,10,@Now));
                    UPDATE dbo.PdfReportJobs SET State='Running',AttemptCount=AttemptCount+1,ExecutionId=@ExecutionId,
                        LeaseUntil=DATEADD(MINUTE,5,@Now),DispatchAfter=DATEADD(MINUTE,5,@Now),DocumentId=@DocumentId,ErrorCode=NULL
                        WHERE Id=@Id;
                    INSERT @Claim VALUES(@OrganizationId,@OwnerUserId,@RequestId,@SourceVersion,@Locale,@DocumentId,@TraceParent);
                END;
            END;
        END;
        COMMIT TRANSACTION;
        SELECT OrganizationId,OwnerUserId,RequestId,SourceVersion,Locale,DocumentId,TraceParent FROM @Claim;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
