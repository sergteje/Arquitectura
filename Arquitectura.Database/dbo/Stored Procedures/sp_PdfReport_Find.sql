CREATE PROCEDURE dbo.sp_PdfReport_Find
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@Now DATETIMEOFFSET(7)=SYSUTCDATETIME();
        DECLARE @Result TABLE(Id UNIQUEIDENTIFIER,RequestId BIGINT,SourceVersion BINARY(8),Locale VARCHAR(5),
            State VARCHAR(16),DocumentId UNIQUEIDENTIFIER NULL,ErrorCode VARCHAR(64) NULL,CreatedAt DATETIMEOFFSET(7),ExpiresAt DATETIMEOFFSET(7));
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active=1 AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='requests.read')
            AND EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.read')
        BEGIN
            INSERT @Result
                SELECT j.Id,j.RequestId,j.SourceVersion,j.Locale,j.State,d.Id,j.ErrorCode,j.CreatedAt,j.ExpiresAt
                FROM dbo.PdfReportJobs j
                LEFT JOIN dbo.PrivateDocuments d ON j.State='Completed' AND d.Id=j.DocumentId
                    AND d.OrganizationId=j.OrganizationId AND d.OwnerUserId=j.OwnerUserId AND d.StorageScope=j.StorageScope
                    AND d.State=1 AND d.ExpiresAt>@Now
                WHERE j.Id=@Id AND j.StorageScope=@StorageScope AND j.OrganizationId=@OrganizationId
                    AND j.OwnerUserId=@OwnerUserId AND j.ExpiresAt>@Now;
        END;
        COMMIT TRANSACTION;
        SELECT Id,RequestId,SourceVersion,Locale,State,DocumentId,ErrorCode,CreatedAt,ExpiresAt FROM @Result;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
