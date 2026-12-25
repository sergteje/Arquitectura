-- The export row is the durable outbox. Reserve a bounded batch before enqueueing.
-- A crash between reserving and enqueueing becomes eligible again in five minutes.
CREATE PROCEDURE [dbo].[sp_GetExportDispatchBatch]
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIME2 = SYSUTCDATETIME();

    UPDATE dbo.ExportRequests
    SET Status = 'Failed', ErrorMessage = 'Export expired or its recovery attempts were exhausted.',
        CompletedAt = @Now, ExecutionId = NULL, LeaseUntil = NULL, DispatchAfter = NULL
    WHERE (Status = 'Pending' OR (Status = 'Processing' AND (LeaseUntil IS NULL OR LeaseUntil <= @Now)))
      AND (Attempts >= 3 OR CreatedAt <= DATEADD(DAY, -1, @Now));

    -- Keep terminal status available for a bounded diagnostic window. File retention is
    -- independently enforced by the recovery service.
    DELETE TOP (100) FROM dbo.ExportRequests
    WHERE Status IN ('Completed', 'Failed') AND CompletedAt <= DATEADD(DAY, -7, @Now);

    ;WITH Due AS
    (
        SELECT TOP (20) RequestId, UserId, DispatchAfter
        FROM dbo.ExportRequests WITH (UPDLOCK)
        WHERE (Status = 'Pending' OR (Status = 'Processing' AND (LeaseUntil IS NULL OR LeaseUntil <= @Now)))
          AND Attempts < 3 AND CreatedAt > DATEADD(DAY, -1, @Now)
          AND (DispatchAfter IS NULL OR DispatchAfter <= @Now)
        ORDER BY CreatedAt, Id
    )
    UPDATE Due
    SET DispatchAfter = DATEADD(MINUTE, 5, @Now)
    OUTPUT inserted.RequestId, inserted.UserId;
END
GO
