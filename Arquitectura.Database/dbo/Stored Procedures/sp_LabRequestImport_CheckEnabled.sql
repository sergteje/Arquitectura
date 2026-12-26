-- Cheap preflight before an uploaded document is opened or parsed. The final store/commit
-- independently checks this flag under the same authorization lock.
CREATE PROCEDURE dbo.sp_LabRequestImport_CheckEnabled
    @OrganizationId BIGINT,@ActorUserId INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Active BIT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        IF @Status=0 AND (
            NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.write')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.notes.read')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='documents.read'))
            SET @Status=2;
        IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId AND BranchId IS NULL AND ImportEnabled=0)
            SET @Status=21;
        IF @Status=0 COMMIT TRANSACTION; ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,CASE WHEN @Status=0 THEN N'true' END AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
