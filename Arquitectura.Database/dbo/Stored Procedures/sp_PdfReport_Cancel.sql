CREATE PROCEDURE dbo.sp_PdfReport_Cancel
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER, @RequirePanelPermissions BIT=0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@State VARCHAR(16),@Code INT=1,@ExpiresAt DATETIMEOFFSET(7);
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active=1 AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='requests.read')
            AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.write')
            AND (@RequirePanelPermissions=0 OR (
                EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='jobs.read')
                AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='jobs.manage')
                AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.read')
            ))
        BEGIN
            SELECT @State=State,@ExpiresAt=ExpiresAt FROM dbo.PdfReportJobs WITH (UPDLOCK,HOLDLOCK)
                WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId;
            IF @ExpiresAt<=SYSUTCDATETIME() SET @State=NULL;
            IF @State IN ('Pending','Running','Cancelled')
            BEGIN
                -- Invalidate the execution fence immediately. A worker may still be rendering,
                -- but cannot make its pending document Ready. Pending cleanup is independent.
                UPDATE dbo.PdfReportJobs SET State='Cancelled',ExecutionId=NULL,LeaseUntil=NULL,DocumentId=NULL,
                    ErrorCode='PDF_JOB_CANCELLED' WHERE Id=@Id;
                SET @Code=0;
            END
            ELSE IF @State IS NOT NULL SET @Code=2;
        END;
        COMMIT TRANSACTION;
        SELECT @Code;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
