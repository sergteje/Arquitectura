CREATE PROCEDURE dbo.sp_LabRequestGrid_Preferences
    @OrganizationId BIGINT,@ActorUserId INT,@AccessMask TINYINT,
    @Operation VARCHAR(8),@PreferencesJson NVARCHAR(MAX)=NULL,
    @SchemaVersion INT=1,@ExpectedRevision INT=NULL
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
        DECLARE @Revision INT=0,@UpdatedAt DATETIME,@Now DATETIME=GETUTCDATE();
        SELECT @Revision=Revision,@UpdatedAt=UpdatedAt FROM dbo.UserTablePreferences WITH (UPDLOCK,HOLDLOCK)
        WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND UserId=@ActorUserId AND TableId=@TableId;
        IF @Operation='get'
        BEGIN
            SELECT 0 AS Status;
            SELECT PreferencesJson,SchemaVersion,Revision,UpdatedAt FROM dbo.UserTablePreferences
            WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND UserId=@ActorUserId AND TableId=@TableId;
        END
        ELSE IF @Operation='delete'
        BEGIN
            INSERT dbo.UserTablePreferencesHistory(UserId,TableId,OrganizationId,AccessMask,PreferencesJson,SchemaVersion,Revision,ChangeType,ChangedAt)
            SELECT UserId,TableId,OrganizationId,AccessMask,PreferencesJson,SchemaVersion,Revision,'DELETE',@Now
            FROM dbo.UserTablePreferences WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND UserId=@ActorUserId AND TableId=@TableId;
            DELETE dbo.UserTablePreferences WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND UserId=@ActorUserId AND TableId=@TableId;
            SELECT 0 AS Status;
        END
        ELSE IF @Operation='save'
        BEGIN
            IF @PreferencesJson IS NULL OR ISJSON(@PreferencesJson)<>1 OR DATALENGTH(@PreferencesJson)>262144
                OR @SchemaVersion IS NULL OR @SchemaVersion<>1 OR @ExpectedRevision IS NULL OR @ExpectedRevision<0 OR @Revision=2147483647
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
            IF @ExpectedRevision<>@Revision
            BEGIN COMMIT TRANSACTION; SELECT 4 AS Status,@Revision AS Revision,@UpdatedAt AS UpdatedAt; RETURN; END;
            DECLARE @Type NVARCHAR(20)=CASE WHEN @Revision=0 THEN 'INSERT' ELSE 'UPDATE' END;
            IF @Revision=0
                INSERT dbo.UserTablePreferences(UserId,TableId,OrganizationId,AccessMask,PreferencesJson,SchemaVersion,Revision,CreatedAt,UpdatedAt)
                VALUES(@ActorUserId,@TableId,@OrganizationId,@AccessMask,@PreferencesJson,@SchemaVersion,1,@Now,@Now);
            ELSE
                UPDATE dbo.UserTablePreferences SET PreferencesJson=@PreferencesJson,SchemaVersion=@SchemaVersion,Revision=@Revision+1,UpdatedAt=@Now
                WHERE OrganizationId=@OrganizationId AND AccessMask=@AccessMask AND UserId=@ActorUserId AND TableId=@TableId;
            INSERT dbo.UserTablePreferencesHistory(UserId,TableId,OrganizationId,AccessMask,PreferencesJson,SchemaVersion,Revision,ChangeType,ChangedAt)
            VALUES(@ActorUserId,@TableId,@OrganizationId,@AccessMask,@PreferencesJson,@SchemaVersion,@Revision+1,@Type,@Now);
            SELECT 0 AS Status,@Revision+1 AS Revision,@Now AS UpdatedAt;
        END
        ELSE SELECT 3 AS Status;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
