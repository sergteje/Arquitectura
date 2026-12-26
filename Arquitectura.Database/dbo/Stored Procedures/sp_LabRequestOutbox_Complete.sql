CREATE PROCEDURE dbo.sp_LabRequestOutbox_Complete @EventId UNIQUEIDENTIFIER,@LeaseId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Held UNIQUEIDENTIFIER;
        SELECT @Held=LeaseId FROM dbo.LabRequestOutbox WITH (UPDLOCK,HOLDLOCK) WHERE EventId=@EventId;
        -- This instant is sampled after the row lock, not before waiting for it.
        DECLARE @Now DATETIME2(7)=SYSUTCDATETIME(),@Valid BIT;
        UPDATE dbo.LabRequestOutbox
        SET State='completed',LeaseId=NULL,LeaseUntilUtc=NULL,CompletedAtUtc=@Now,LastErrorCode=NULL
        WHERE EventId=@EventId AND State='leased' AND LeaseId=@LeaseId AND LeaseId=@Held AND LeaseUntilUtc>@Now
          AND EXISTS(SELECT 1 FROM dbo.LabRequestOutboxReceipts WHERE EventId=@EventId);
        SET @Valid=CASE WHEN @@ROWCOUNT=1 THEN 1 ELSE 0 END;
        COMMIT TRANSACTION;
        SELECT @Valid;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
