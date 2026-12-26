CREATE PROCEDURE dbo.sp_Document_Complete
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER, @SizeBytes BIGINT, @Sha256 BINARY(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT;
        -- Serialize with RBAC mutations and recheck active actor, membership and permission.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        DECLARE @Result TABLE (Id UNIQUEIDENTIFIER, FileName NVARCHAR(120), ContentType VARCHAR(100), SizeBytes BIGINT, Sha256 BINARY(32), ExpiresAt DATETIMEOFFSET(7));
        IF @Active=1 AND EXISTS (
            SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId)
            WHERE PermissionCode='documents.write'
        )
        BEGIN
            DECLARE @Now DATETIMEOFFSET(7)=SYSUTCDATETIME();
            UPDATE dbo.PrivateDocuments SET State=1, SizeBytes=@SizeBytes, Sha256=@Sha256, ExpiresAt=DATEADD(HOUR,24,@Now)
                OUTPUT inserted.Id, inserted.FileName, inserted.ContentType, inserted.SizeBytes, inserted.Sha256, inserted.ExpiresAt INTO @Result
                WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId AND State=0 AND SourceRequestId IS NULL AND ExpiresAt>@Now;
        END;
        COMMIT TRANSACTION;
        SELECT Id,FileName,ContentType,SizeBytes,Sha256,ExpiresAt FROM @Result;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
