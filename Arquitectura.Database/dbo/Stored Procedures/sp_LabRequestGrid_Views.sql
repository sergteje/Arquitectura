CREATE PROCEDURE dbo.sp_LabRequestGrid_Views
    @OrganizationId BIGINT,@ActorUserId INT,@AccessMask TINYINT,
    @Operation VARCHAR(8),@Id INT=NULL,@Name NVARCHAR(MAX)=NULL,@Description NVARCHAR(MAX)=NULL,
    @ConfigurationJson NVARCHAR(MAX)=NULL,@IsDefault BIT=0,@IsShared BIT=0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@Mask TINYINT=0,@TableId INT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
        BEGIN COMMIT TRANSACTION; SELECT 1 AS Status; RETURN; END;
        SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
        IF @AccessMask IS NULL OR @AccessMask NOT IN (1,2,5,6) OR @Mask<>@AccessMask
        BEGIN COMMIT TRANSACTION; SELECT 2 AS Status; RETURN; END;
        SELECT @TableId=Id FROM dbo.TableDefinitions WHERE TableKey=N'LabRequests' AND IsActive=1;
        IF @TableId IS NULL
        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        IF @Operation IN ('list','get')
        BEGIN
            IF @Operation='get' AND NOT EXISTS(SELECT 1 FROM dbo.UserTableViews WHERE OrganizationId=@OrganizationId
                AND AccessMask=@AccessMask AND TableId=@TableId AND Id=@Id AND (UserId=@ActorUserId OR IsShared=1))
            BEGIN COMMIT TRANSACTION; SELECT 5 AS Status; RETURN; END;
            SELECT 0 AS Status;
            SELECT Id,N'LabRequests' AS TableKey,Name,Description,ConfigurationJson,
                CAST(CASE WHEN UserId=@ActorUserId THEN IsDefault ELSE 0 END AS BIT) AS IsDefault,IsShared,
                CAST(CASE WHEN UserId=@ActorUserId THEN 1 ELSE 0 END AS BIT) AS IsOwner,CreatedAt,UpdatedAt
            FROM dbo.UserTableViews
            WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND TableId=@TableId
                AND (UserId=@ActorUserId OR IsShared=1) AND (@Operation='list' OR Id=@Id)
            ORDER BY CASE WHEN UserId=@ActorUserId THEN 0 ELSE 1 END,Name,Id;
        END
        ELSE
        BEGIN
            IF @Operation IS NULL OR @Operation NOT IN ('create','update','delete','default')
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
            IF @Operation<>'create' AND NOT EXISTS(SELECT 1 FROM dbo.UserTableViews WHERE OrganizationId=@OrganizationId
                AND AccessMask=@AccessMask AND TableId=@TableId AND Id=@Id AND UserId=@ActorUserId)
            BEGIN COMMIT TRANSACTION; SELECT 5 AS Status; RETURN; END;
            IF @Operation IN ('create','update')
            BEGIN
                IF @Name IS NULL OR LEN(@Name)=0 OR DATALENGTH(@Name)>200 OR DATALENGTH(@Description)>1000
                    OR @IsShared IS NULL OR @IsDefault IS NULL OR @ConfigurationJson IS NULL OR ISJSON(@ConfigurationJson)<>1 OR DATALENGTH(@ConfigurationJson)>262144
                BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
                IF @IsShared=1 AND (@AccessMask & 2)<>2
                BEGIN COMMIT TRANSACTION; SELECT 2 AS Status; RETURN; END;
                IF EXISTS(SELECT 1 FROM dbo.UserTableViews WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask
                    AND TableId=@TableId AND UserId=@ActorUserId AND Name=@Name AND (@Operation='create' OR Id<>@Id))
                BEGIN COMMIT TRANSACTION; SELECT 6 AS Status; RETURN; END;
            END;
            DECLARE @Now DATETIME=GETUTCDATE();
            IF @Operation='default' OR (@Operation='create' AND @IsDefault=1)
                UPDATE dbo.UserTableViews SET IsDefault=0,UpdatedAt=@Now WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask
                AND TableId=@TableId AND UserId=@ActorUserId AND IsDefault=1;
            IF @Operation='create'
            BEGIN
                INSERT dbo.UserTableViews(UserId,TableId,OrganizationId,AccessMask,Name,Description,ConfigurationJson,IsDefault,IsShared,CreatedAt,UpdatedAt)
                VALUES(@ActorUserId,@TableId,@OrganizationId,@AccessMask,@Name,@Description,@ConfigurationJson,@IsDefault,@IsShared,@Now,@Now);
                SET @Id=CONVERT(INT,SCOPE_IDENTITY());
            END
            ELSE IF @Operation='update'
                UPDATE dbo.UserTableViews SET Name=@Name,Description=@Description,ConfigurationJson=@ConfigurationJson,IsShared=@IsShared,UpdatedAt=@Now
                WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND TableId=@TableId AND Id=@Id AND UserId=@ActorUserId;
            ELSE IF @Operation='delete'
                DELETE dbo.UserTableViews WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND TableId=@TableId AND Id=@Id AND UserId=@ActorUserId;
            ELSE UPDATE dbo.UserTableViews SET IsDefault=1,UpdatedAt=@Now
                WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND TableId=@TableId AND Id=@Id AND UserId=@ActorUserId;
            SELECT 0 AS Status,@Id AS Id;
        END
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
