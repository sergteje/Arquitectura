CREATE PROCEDURE dbo.sp_GetScopedExportRequest
    @OrganizationId BIGINT,@UserId INT,@RequestId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@Mask TINYINT=0,@Required TINYINT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@UserId AND m.IsActive=1 AND u.IsActive=1)
        BEGIN COMMIT TRANSACTION; SELECT 1 AS Status; RETURN; END;
        SELECT @Required=AccessMask FROM dbo.ExportRequests WHERE RequestId=@RequestId AND UserId=@UserId
            AND OrganizationId=@OrganizationId AND AccessMask IN (1,2,5,6) AND TableKey=N'LabRequests';
        IF @Required IS NULL
        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@UserId);
        IF @Mask=0 OR ((@Required & 2)=2 AND (@Mask & 2)<>2) OR ((@Required & 4)=4 AND (@Mask & 4)<>4)
        BEGIN COMMIT TRANSACTION; SELECT 2 AS Status; RETURN; END;
        SELECT 0 AS Status;
    SELECT
        RequestId, OrganizationId, AccessMask, UserId,
        TableKey,
        Status,
        FiltersJson,
        Search,
        SortingJson,
        Page,
        PageSize,
        AllFiltered,
        Format,
        SortColumn,
        SortDirection,
        FileName,
        FilePath,
        ErrorMessage,
        CreatedAt,
        CompletedAt,
        ExpiresAt
    FROM dbo.ExportRequests
    WHERE RequestId=@RequestId AND UserId=@UserId AND OrganizationId=@OrganizationId AND AccessMask=@Required AND TableKey=N'LabRequests';
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
