CREATE PROCEDURE dbo.sp_LabRequestOutbox_Fail @EventId UNIQUEIDENTIFIER,@LeaseId UNIQUEIDENTIFIER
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
        SET State=CASE WHEN AttemptCount>=5 THEN 'dead' ELSE 'pending' END,
            NextAttemptUtc=DATEADD(SECOND,CASE AttemptCount WHEN 1 THEN 30 WHEN 2 THEN 60 WHEN 3 THEN 120 ELSE 240 END,@Now),
            LeaseId=NULL,LeaseUntilUtc=NULL,CompletedAtUtc=CASE WHEN AttemptCount>=5 THEN @Now ELSE NULL END,
            LastErrorCode='OUTBOX_CONSUMER_FAILED'
        WHERE EventId=@EventId AND State='leased' AND LeaseId=@LeaseId AND LeaseId=@Held AND LeaseUntilUtc>@Now;
        SET @Valid=CASE WHEN @@ROWCOUNT=1 THEN 1 ELSE 0 END;
        COMMIT TRANSACTION;
        SELECT @Valid;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
