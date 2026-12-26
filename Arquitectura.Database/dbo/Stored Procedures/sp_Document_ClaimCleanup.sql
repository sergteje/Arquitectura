CREATE PROCEDURE dbo.sp_Document_ClaimCleanup
    @StorageScope UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIMEOFFSET(7)=SYSUTCDATETIME();
    -- Atomic reservation. Failed attempts become eligible again after five minutes.
    ;WITH Candidates AS (
        SELECT TOP (50) * FROM dbo.PrivateDocuments WITH (UPDLOCK, ROWLOCK)
        WHERE StorageScope=@StorageScope AND (State=2 OR ExpiresAt<=@Now)
            AND (CleanupAttemptAt IS NULL OR CleanupAttemptAt<=DATEADD(MINUTE,-5,@Now))
        ORDER BY CleanupAttemptAt, ExpiresAt, Id
    )
    UPDATE Candidates SET State=2,CleanupAttemptAt=@Now OUTPUT inserted.Id;
END;
