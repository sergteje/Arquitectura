-- Internal worker lookup only; current permission is checked before work and at completion.
CREATE PROCEDURE dbo.sp_GetScopedExportWorkerRequest
    @UserId INT,@RequestId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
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
        ExpiresAt,
        TraceParent
    FROM dbo.ExportRequests
    WHERE RequestId=@RequestId AND UserId=@UserId AND OrganizationId IS NOT NULL AND AccessMask IN (1,2,5,6) AND TableKey=N'LabRequests';
END;
