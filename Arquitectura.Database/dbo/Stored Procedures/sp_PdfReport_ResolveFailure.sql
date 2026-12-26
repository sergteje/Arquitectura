CREATE PROCEDURE dbo.sp_PdfReport_ResolveFailure
    @StorageScope UNIQUEIDENTIFIER, @Id UNIQUEIDENTIFIER, @ExecutionId UNIQUEIDENTIFIER, @Retry BIT, @ErrorCode VARCHAR(64)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @DocumentId UNIQUEIDENTIFIER,@OrganizationId BIGINT,@OwnerUserId INT,@Now DATETIMEOFFSET(7);
        SELECT @DocumentId=DocumentId,@OrganizationId=OrganizationId,@OwnerUserId=OwnerUserId FROM dbo.PdfReportJobs WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@Id AND StorageScope=@StorageScope AND State='Running' AND ExecutionId=@ExecutionId;
        SET @Now=SYSUTCDATETIME();
        IF @DocumentId IS NOT NULL
        BEGIN
            UPDATE dbo.PrivateDocuments SET State=2 WHERE Id=@DocumentId AND StorageScope=@StorageScope
                AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId AND State=0;
            UPDATE dbo.PdfReportJobs SET State=CASE WHEN @Retry=1 THEN 'Pending' ELSE 'Failed' END,
                ExecutionId=NULL,LeaseUntil=NULL,DocumentId=NULL,ErrorCode=CASE WHEN @Retry=1 THEN NULL ELSE COALESCE(@ErrorCode,'PDF_JOB_FAILED') END,
                DispatchAfter=@Now WHERE Id=@Id;
        END;
        COMMIT TRANSACTION;
        SELECT CAST(1 AS BIT);
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
