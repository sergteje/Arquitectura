CREATE PROCEDURE dbo.sp_Document_Find
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@LockedId UNIQUEIDENTIFIER,@Now DATETIMEOFFSET(7);
        -- Serialize with RBAC mutations and recheck active actor, membership and permission.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        DECLARE @Result TABLE (Id UNIQUEIDENTIFIER, FileName NVARCHAR(120), ContentType VARCHAR(100), SizeBytes BIGINT, Sha256 BINARY(32), ExpiresAt DATETIMEOFFSET(7));
        IF @Active=1 AND EXISTS (
            SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId)
            WHERE PermissionCode='documents.read'
        )
        BEGIN
            SELECT @LockedId=Id FROM dbo.PrivateDocuments WITH (UPDLOCK,HOLDLOCK)
                WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId;
            SET @Now=SYSUTCDATETIME();
            INSERT @Result
                SELECT Id,FileName,ContentType,SizeBytes,Sha256,ExpiresAt FROM dbo.PrivateDocuments
                WHERE Id=@LockedId AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId AND State=1 AND ExpiresAt>@Now
                    AND (SourceRequestId IS NULL OR EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId)
                        WHERE PermissionCode='requests.read'));
        END;
        COMMIT TRANSACTION;
        SELECT Id,FileName,ContentType,SizeBytes,Sha256,ExpiresAt FROM @Result;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
