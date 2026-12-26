CREATE PROCEDURE dbo.sp_LabRequestGrid_Definition
    @OrganizationId BIGINT,@ActorUserId INT,@RequiredAccessMask TINYINT=NULL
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
        BEGIN COMMIT TRANSACTION; SELECT 1 AS Status,CAST(0 AS TINYINT) AS AccessMask; RETURN; END;
        SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
        IF @Mask=0 OR (@RequiredAccessMask IS NOT NULL AND (
             @RequiredAccessMask NOT IN (1,2,5,6)
             OR ((@RequiredAccessMask & 2)=2 AND (@Mask & 2)<>2)
             OR ((@RequiredAccessMask & 4)=4 AND (@Mask & 4)<>4)))
        BEGIN COMMIT TRANSACTION; SELECT 2 AS Status,CAST(0 AS TINYINT) AS AccessMask; RETURN; END;
        SET @Mask=COALESCE(@RequiredAccessMask,@Mask);
        SELECT @TableId=Id FROM dbo.TableDefinitions WHERE TableKey=N'LabRequests' AND IsActive=1;
        IF @TableId IS NULL
        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status,CAST(0 AS TINYINT) AS AccessMask; RETURN; END;

        SELECT 0 AS Status,@Mask AS AccessMask;
        SELECT TableKey,DisplayName AS Title,Description,DefinitionVersion,COALESCE((SELECT DefaultPageSize FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId AND BranchId IS NULL),DefaultPageSize) AS DefaultPageSize,MaxPageSize,DefaultDensity,
            AllowGlobalSearch,AllowColumnReorder,AllowColumnResize,AllowColumnVisibility,AllowColumnPinning,AllowSelection,AllowExport
        FROM dbo.TableDefinitions WHERE Id=@TableId;
        SELECT ColumnKey,DisplayName AS Title,Description,DataType,Renderer,Format,IsSortable,IsFilterable,
            IsVisibleByDefault,IsAlwaysVisible,IsSearchable,IsResizable,IsReorderable,IsPinnable,SortOrder,
            Width,MinWidth,MaxWidth,Alignment,FilterType,AllowedOperatorsJson,DefaultValue,MetadataJson
        FROM dbo.TableColumns WHERE TableId=@TableId AND IsActive=1
            AND (ColumnKey IN (N'Id',N'Subject',N'State',N'CreatedAt',N'UpdatedAt',N'LineCount')
                OR ((@Mask & 4)=4 AND ColumnKey=N'Notes'))
        ORDER BY SortOrder,ColumnKey;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
