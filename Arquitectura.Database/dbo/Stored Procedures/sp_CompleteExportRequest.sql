-- Finishes or releases only the current, unexpired worker lease.
CREATE PROCEDURE [dbo].[sp_CompleteExportRequest]
    @RequestId UNIQUEIDENTIFIER,
    @ExecutionId UNIQUEIDENTIFIER,
    @Status NVARCHAR(20),
    @FilePath NVARCHAR(500) = NULL,
    @FileName NVARCHAR(200) = NULL,
    @ErrorMessage NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Status IS NULL OR @Status NOT IN ('Pending', 'Completed', 'Failed')
        THROW 51000, 'Invalid export completion status.', 1;

    DECLARE @Now DATETIME2 = SYSUTCDATETIME();
    UPDATE dbo.ExportRequests
    SET Status = @Status,
        FilePath = @FilePath,
        FileName = @FileName,
        ErrorMessage = @ErrorMessage,
        CompletedAt = CASE WHEN @Status IN ('Completed', 'Failed') THEN @Now ELSE NULL END,
        ExpiresAt = CASE WHEN @Status = 'Completed' THEN DATEADD(DAY, 1, @Now) ELSE NULL END,
        ExecutionId = NULL,
        LeaseUntil = NULL,
        DispatchAfter = NULL
    WHERE RequestId = @RequestId AND Status = 'Processing'
      AND ExecutionId = @ExecutionId AND LeaseUntil > @Now;

    SELECT @@ROWCOUNT AS UpdatedRows;
END
GO
