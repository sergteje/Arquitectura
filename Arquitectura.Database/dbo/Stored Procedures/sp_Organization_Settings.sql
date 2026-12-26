CREATE PROCEDURE dbo.sp_Organization_Settings
    @OrganizationId BIGINT, @ActorUserId INT, @BranchId BIGINT = NULL,
    @Write BIT = 0, @ExpectedVersion VARBINARY(MAX) = NULL,
    @ImportEnabled BIT = NULL, @DefaultPageSize INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,
                @Version BINARY(8)=0x0000000000000000,@OldEnabled BIT,@OldSize INT,
                @InheritedEnabled BIT=1,@InheritedSize INT=20,@CanManage BIT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        IF @Status=0 AND @BranchId IS NOT NULL AND NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationBranchMembers
            WHERE OrganizationId=@OrganizationId AND BranchId=@BranchId AND UserId=@ActorUserId)
            SET @Status=3;
        IF @Status=0 AND EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='organizations.roles.manage') SET @CanManage=1;
        IF @Status=0 AND @Write=1 AND @CanManage=0 SET @Status=2;
        IF @Status=0 AND @Write=1 AND (@ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8
            OR (@DefaultPageSize IS NOT NULL AND @DefaultPageSize NOT BETWEEN 10 AND 100))
            SET @Status=4;
        IF @Status=0
        BEGIN
            SELECT @Version=Version,@OldEnabled=ImportEnabled,@OldSize=DefaultPageSize
            FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId
                AND (BranchId=@BranchId OR (BranchId IS NULL AND @BranchId IS NULL));
            IF @Write=1
            BEGIN
                IF @ExpectedVersion<>@Version SET @Status=5;
                ELSE
                BEGIN
                    IF @Version=0x0000000000000000
                        INSERT dbo.OrganizationSettings(OrganizationId,BranchId,ImportEnabled,DefaultPageSize)
                        VALUES(@OrganizationId,@BranchId,@ImportEnabled,@DefaultPageSize);
                    ELSE
                        UPDATE dbo.OrganizationSettings SET ImportEnabled=@ImportEnabled,DefaultPageSize=@DefaultPageSize
                        WHERE OrganizationId=@OrganizationId AND (BranchId=@BranchId OR (BranchId IS NULL AND @BranchId IS NULL));
                    INSERT dbo.OrganizationSettingsAudit(OrganizationId,BranchId,ActorUserId,OldImportEnabled,NewImportEnabled,OldDefaultPageSize,NewDefaultPageSize)
                    VALUES(@OrganizationId,@BranchId,@ActorUserId,@OldEnabled,@ImportEnabled,@OldSize,@DefaultPageSize);
                    SELECT @Version=Version,@OldEnabled=ImportEnabled,@OldSize=DefaultPageSize
                    FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId
                        AND (BranchId=@BranchId OR (BranchId IS NULL AND @BranchId IS NULL));
                END;
            END;
            IF @BranchId IS NOT NULL
                SELECT @InheritedEnabled=COALESCE(ImportEnabled,1),@InheritedSize=COALESCE(DefaultPageSize,20)
                FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId AND BranchId IS NULL;
            IF @Status=0 SELECT @Payload=(SELECT CONVERT(VARCHAR(20),@BranchId) AS branchId,
                CONVERT(VARCHAR(16),CASE WHEN @CanManage=1 THEN @Version ELSE 0x0000000000000000 END,2) AS version,
                CASE WHEN @CanManage=1 THEN @OldEnabled END AS importEnabled,CASE WHEN @CanManage=1 THEN @OldSize END AS defaultPageSize,
                CONVERT(BIT,COALESCE(@OldEnabled,@InheritedEnabled)) AS effectiveImportEnabled,
                COALESCE(@OldSize,@InheritedSize) AS effectiveDefaultPageSize FOR JSON PATH,INCLUDE_NULL_VALUES,WITHOUT_ARRAY_WRAPPER);
        END;
        IF @Status=0 COMMIT TRANSACTION; ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
