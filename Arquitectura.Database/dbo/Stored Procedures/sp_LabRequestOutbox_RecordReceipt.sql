CREATE PROCEDURE dbo.sp_LabRequestOutbox_RecordReceipt @EventId UNIQUEIDENTIFIER,@LeaseId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Held UNIQUEIDENTIFIER;
        SELECT @Held=LeaseId FROM dbo.LabRequestOutbox WITH (UPDLOCK,HOLDLOCK) WHERE EventId=@EventId;
        -- Start the deadline check only once the row lock is acquired.
        DECLARE @Now DATETIME2(7)=SYSUTCDATETIME(),@Valid BIT=0;
        IF @Held=@LeaseId AND EXISTS(SELECT 1 FROM dbo.LabRequestOutbox
            WHERE EventId=@EventId AND State='leased' AND LeaseId=@LeaseId AND LeaseUntilUtc>@Now)
        BEGIN
            IF NOT EXISTS(SELECT 1 FROM dbo.LabRequestOutboxReceipts WHERE EventId=@EventId)
                INSERT dbo.LabRequestOutboxReceipts(EventId,RecordedAtUtc) VALUES(@EventId,@Now);
            SET @Valid=1;
        END;
        COMMIT TRANSACTION;
        SELECT @Valid;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
