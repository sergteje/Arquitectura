-- =============================================
-- sp_CompleteExportRequest
-- Updates an export request with its terminal state and file metadata
-- =============================================
CREATE PROCEDURE [dbo].[sp_CompleteExportRequest]
    @RequestId UNIQUEIDENTIFIER,
    @Status NVARCHAR(20),
    @FilePath NVARCHAR(500) = NULL,
    @FileName NVARCHAR(200) = NULL,
    @ErrorMessage NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @Status IS NULL OR @Status NOT IN ('Processing', 'Completed', 'Failed')
    BEGIN
        RAISERROR('Invalid export status: %s', 16, 1, @Status);
        RETURN;
    END

    DECLARE @Now DATETIME = GETUTCDATE();

    UPDATE dbo.ExportRequests
    SET Status = @Status,
        FilePath = @FilePath,
        FileName = @FileName,
        ErrorMessage = @ErrorMessage,
        CompletedAt = CASE WHEN @Status IN ('Completed', 'Failed') THEN @Now ELSE CompletedAt END,
        ExpiresAt = CASE WHEN @Status = 'Completed' THEN DATEADD(DAY, 1, @Now) ELSE ExpiresAt END
    WHERE RequestId = @RequestId;

    SELECT @@ROWCOUNT AS UpdatedRows;
END
GO
