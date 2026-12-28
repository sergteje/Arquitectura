-- =============================================
-- sp_GetExportRequest
-- Reads one export request owned by the user
-- =============================================
CREATE PROCEDURE [dbo].[sp_GetExportRequest]
    @UserId INT,
    @RequestId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        RequestId,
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
    WHERE OrganizationId IS NULL AND AccessMask=0 AND RequestId = @RequestId AND UserId = @UserId;
END
GO
