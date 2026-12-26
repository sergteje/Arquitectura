-- SQL is the concurrency authority even if a duplicate Hangfire job is delivered.
CREATE PROCEDURE [dbo].[sp_ClaimExportRequest]
    @RequestId UNIQUEIDENTIFIER,
    @UserId INT,
    @ExecutionId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIME2 = SYSUTCDATETIME();
    UPDATE dbo.ExportRequests
    SET Status = 'Processing', ExecutionId = @ExecutionId,
        LeaseUntil = DATEADD(MINUTE, 10, @Now), Attempts = Attempts + 1
    WHERE ((OrganizationId IS NULL AND AccessMask=0 AND TableKey<>N'LabRequests') OR (OrganizationId IS NOT NULL AND AccessMask IN (1,2,5,6) AND TableKey=N'LabRequests')) AND RequestId = @RequestId AND UserId = @UserId
      AND (Status = 'Pending' OR (Status = 'Processing' AND (LeaseUntil IS NULL OR LeaseUntil <= @Now)))
      AND Attempts < 3 AND CreatedAt > DATEADD(DAY, -1, @Now);
    SELECT @@ROWCOUNT AS ClaimedRows;
END
GO
