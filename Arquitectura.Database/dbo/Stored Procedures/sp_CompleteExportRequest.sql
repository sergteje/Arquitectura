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
    BEGIN SELECT 0 AS UpdatedRows; RETURN; END;

    SET XACT_ABORT ON;
    DECLARE @OrganizationId BIGINT,@UserId INT,@Required TINYINT,@Revoked BIT=0;
    SELECT @OrganizationId=OrganizationId,@UserId=UserId,@Required=AccessMask
    FROM dbo.ExportRequests WHERE RequestId=@RequestId AND ExecutionId=@ExecutionId;
    BEGIN TRY
    BEGIN TRANSACTION;
    IF @OrganizationId IS NOT NULL AND @Status='Completed'
    BEGIN
        DECLARE @Active BIT,@Mask TINYINT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@UserId);
        IF @Active IS NULL OR @Active=0 OR @Mask=0 OR ((@Required & 2)=2 AND (@Mask & 2)<>2)
            OR ((@Required & 4)=4 AND (@Mask & 4)<>4) OR NOT EXISTS(
                SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
                WHERE m.OrganizationId=@OrganizationId AND m.UserId=@UserId AND m.IsActive=1 AND u.IsActive=1)
        BEGIN
            SET @Revoked=1; SET @Status='Failed'; SET @FilePath=NULL; SET @FileName=NULL;
            SET @ErrorMessage=N'Organization authorization is required.';
        END;
    END;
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
      AND ((OrganizationId IS NULL AND @OrganizationId IS NULL AND AccessMask=0 AND TableKey<>N'LabRequests')
           OR (OrganizationId=@OrganizationId AND AccessMask=@Required AND TableKey=N'LabRequests'))
      AND ExecutionId = @ExecutionId AND LeaseUntil > @Now;

    DECLARE @Rows INT=@@ROWCOUNT;
    COMMIT TRANSACTION;
    -- Outcome 2 proves the exact current lease was atomically failed for revoked authorization.
    SELECT CASE WHEN @Rows=1 AND @Revoked=1 THEN 2 ELSE @Rows END AS UpdatedRows;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END
GO
