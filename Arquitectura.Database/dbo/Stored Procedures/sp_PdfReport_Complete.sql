CREATE PROCEDURE dbo.sp_PdfReport_Complete
    @StorageScope UNIQUEIDENTIFIER, @Id UNIQUEIDENTIFIER, @ExecutionId UNIQUEIDENTIFIER, @DocumentId UNIQUEIDENTIFIER,
    @SizeBytes BIGINT, @Sha256 BINARY(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    DECLARE @OrganizationId BIGINT;
    SELECT @OrganizationId=OrganizationId FROM dbo.PdfReportJobs WHERE Id=@Id AND StorageScope=@StorageScope;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@OwnerUserId INT,@RequestId BIGINT,@SourceVersion BINARY(8),
            @ErrorCode VARCHAR(64),@Code INT=1,@Now DATETIMEOFFSET(7),
            @LeaseUntil DATETIMEOFFSET(7),@ExpiresAt DATETIMEOFFSET(7),@LockedDocumentId UNIQUEIDENTIFIER;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        SELECT @OwnerUserId=OwnerUserId,@RequestId=RequestId,@SourceVersion=SourceVersion,
            @LeaseUntil=LeaseUntil,@ExpiresAt=ExpiresAt
            FROM dbo.PdfReportJobs WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND State='Running'
                AND ExecutionId=@ExecutionId AND DocumentId=@DocumentId;
        IF @OwnerUserId IS NOT NULL
        BEGIN
            -- Acquire every potentially blocking publication prerequisite before taking time.
            IF @Active IS NULL OR @Active=0
                OR NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='requests.read')
                OR NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.write')
                SET @ErrorCode='PDF_JOB_NOT_AVAILABLE';
            ELSE IF NOT EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId
                AND RequestId=@RequestId AND Version=@SourceVersion) SET @ErrorCode='PDF_SOURCE_CHANGED';
            ELSE IF @SizeBytes IS NULL OR @SizeBytes NOT BETWEEN 1 AND 10485760 OR @Sha256 IS NULL SET @ErrorCode='DOCUMENT_INVALID';
            SELECT @LockedDocumentId=Id FROM dbo.PrivateDocuments WITH (UPDLOCK,HOLDLOCK)
                WHERE Id=@DocumentId AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId;
            SET @Now=SYSUTCDATETIME();
            -- Do not publish or mark terminal using a stale lease. A later execution or cleanup owns that decision.
            IF @LeaseUntil>@Now AND @ExpiresAt>@Now
            BEGIN
                IF @ErrorCode IS NULL
                BEGIN
                    -- Job state and document Ready commit together; stale executions cannot publish.
                    UPDATE dbo.PrivateDocuments SET State=1,SizeBytes=@SizeBytes,Sha256=@Sha256,ExpiresAt=DATEADD(HOUR,24,@Now)
                        WHERE Id=@LockedDocumentId AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId
                            AND SourceRequestId=@RequestId AND SourceVersion=@SourceVersion AND State=0 AND ExpiresAt>@Now;
                    IF @@ROWCOUNT=0 SET @ErrorCode='DOCUMENT_NOT_AVAILABLE';
                    ELSE
                    BEGIN
                        UPDATE dbo.PdfReportJobs SET State='Completed',ExecutionId=NULL,LeaseUntil=NULL,
                            ExpiresAt=DATEADD(HOUR,24,@Now),ErrorCode=NULL WHERE Id=@Id;
                        SET @Code=0;
                    END;
                END;
                IF @ErrorCode IS NOT NULL
                BEGIN
                    UPDATE dbo.PrivateDocuments SET State=2 WHERE Id=@LockedDocumentId AND State=0
                        AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId;
                    UPDATE dbo.PdfReportJobs SET State='Failed',ExecutionId=NULL,LeaseUntil=NULL,DocumentId=NULL,ErrorCode=@ErrorCode WHERE Id=@Id;
                    SET @Code=2;
                END;
            END;
        END;
        COMMIT TRANSACTION;
        SELECT @Code;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
