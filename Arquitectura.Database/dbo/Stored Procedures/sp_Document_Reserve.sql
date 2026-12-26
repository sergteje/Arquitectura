CREATE PROCEDURE dbo.sp_Document_Reserve
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER, @FileName NVARCHAR(120), @ContentType VARCHAR(100)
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
        DECLARE @Status INT=0;
        IF @Active=1 AND EXISTS (
            SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId)
            WHERE PermissionCode='documents.write'
        )
        BEGIN
            IF (SELECT COUNT_BIG(*) FROM dbo.PrivateDocuments WHERE OrganizationId=@OrganizationId)>=100
                OR (SELECT COUNT_BIG(*) FROM dbo.PrivateDocuments WHERE OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId)>=20
                SET @Status=2;
            ELSE
            BEGIN
                DECLARE @Now DATETIMEOFFSET(7)=SYSUTCDATETIME();
                INSERT dbo.PrivateDocuments(Id, StorageScope, OrganizationId, OwnerUserId, FileName, ContentType, State, CreatedAt, ExpiresAt)
                    VALUES(@Id,@StorageScope,@OrganizationId,@OwnerUserId,@FileName,@ContentType,0,@Now,DATEADD(MINUTE,10,@Now));
                SET @Status=1;
            END;
        END;
        COMMIT TRANSACTION;
        SELECT @Status;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
