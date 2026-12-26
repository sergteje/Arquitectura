CREATE PROCEDURE dbo.sp_Document_MarkDeleted
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT, @Id UNIQUEIDENTIFIER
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
        DECLARE @Deleted BIT=0;
        IF @Active=1 AND EXISTS (
            SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId)
            WHERE PermissionCode='documents.delete'
        )
        BEGIN
            UPDATE dbo.PrivateDocuments SET State=2
                WHERE Id=@Id AND StorageScope=@StorageScope AND OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId AND
                    (State=2 OR (State=1 AND ExpiresAt>SYSUTCDATETIME()));
            IF @@ROWCOUNT=1 SET @Deleted=1;
        END;
        COMMIT TRANSACTION;
        SELECT @Deleted;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
