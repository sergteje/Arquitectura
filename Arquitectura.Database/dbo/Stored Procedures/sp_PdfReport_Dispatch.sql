CREATE PROCEDURE dbo.sp_PdfReport_Dispatch
    @StorageScope UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIMEOFFSET(7)=SYSUTCDATETIME();
    DELETE TOP (50) dbo.PdfReportJobs WHERE StorageScope=@StorageScope AND ExpiresAt<=@Now;
    ;WITH Candidates AS (
        SELECT TOP (20) * FROM dbo.PdfReportJobs WITH (UPDLOCK,ROWLOCK)
        WHERE StorageScope=@StorageScope AND ExpiresAt>@Now AND DispatchAfter<=@Now
            AND (State='Pending' OR (State='Running' AND LeaseUntil<=@Now))
        ORDER BY DispatchAfter,Id
    )
    UPDATE Candidates SET DispatchAfter=DATEADD(SECOND,30,@Now) OUTPUT inserted.Id;
END;
