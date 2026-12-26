CREATE PROCEDURE dbo.sp_LabRequest_CustomFields_Read
    @OrganizationId BIGINT, @ActorUserId INT, @IncludeInactive BIT=0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        ) SET @Status=1;
        DECLARE @AccessMask TINYINT=0;
        IF @Status=0 AND @IncludeInactive=0
            SELECT @AccessMask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
        IF @Status=0 AND (
            (@IncludeInactive=1 AND NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
                WHERE PermissionCode='requests.customFields.manage'))
            OR (@IncludeInactive=0 AND (@AccessMask & 4)<>4)
        ) SET @Status=2;
        IF @Status=0 AND @IncludeInactive IS NULL SET @Status=21;

        IF @Status=0
        BEGIN
            DECLARE @Version BINARY(8)=0x0000000000000000;
            SELECT @Version=Version FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId;
            SET @Payload=(SELECT CONVERT(VARCHAR(16),@Version,2) AS schemaVersion,
                JSON_QUERY(COALESCE((SELECT CONVERT(VARCHAR(20),f.FieldId) AS fieldId,
                    f.[Label] AS [label], f.FieldType AS [type], f.IsRequired AS [required], f.IsActive AS isActive,
                    JSON_QUERY(COALESCE((SELECT o.OptionCode AS [code],o.[Label] AS [label]
                        FROM dbo.LabRequestCustomOptions o
                        WHERE o.OrganizationId=f.OrganizationId AND o.FieldId=f.FieldId
                        ORDER BY o.OptionCode FOR JSON PATH),N'[]')) AS [options]
                    FROM dbo.LabRequestCustomFields f
                    WHERE f.OrganizationId=@OrganizationId AND (@IncludeInactive=1 OR f.IsActive=1)
                    ORDER BY f.FieldId FOR JSON PATH),N'[]')) AS [fields]
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        END;
        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
