CREATE PROCEDURE dbo.sp_LabRequestOutbox_Claim @BatchSize INT,@LeaseSeconds INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @Due TABLE(EventId UNIQUEIDENTIFIER PRIMARY KEY);
    DECLARE @Claimed TABLE(EventId UNIQUEIDENTIFIER PRIMARY KEY, LeaseId UNIQUEIDENTIFIER NOT NULL);
    DECLARE @Result TABLE(EventId UNIQUEIDENTIFIER,OrganizationId BIGINT,ActorUserId INT,RecipientUserId INT,
        RequestId BIGINT,EventType VARCHAR(32),State VARCHAR(16),OccurredAtUtc DATETIMEOFFSET(7),CorrelationId CHAR(32),
        LeaseId UNIQUEIDENTIFIER,LeaseUntilUtc DATETIMEOFFSET(7),AttemptCount INT,TraceParent VARCHAR(55));
    IF @BatchSize IS NULL OR @BatchSize NOT BETWEEN 1 AND 50 OR @LeaseSeconds IS NULL OR @LeaseSeconds NOT BETWEEN 10 AND 120
    BEGIN
        SELECT * FROM @Result;
        RETURN;
    END;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Now DATETIME2(7)=SYSUTCDATETIME();
        -- A worker crash on the final attempt cannot strand an expired lease forever.
        UPDATE TOP (100) dbo.LabRequestOutbox WITH (UPDLOCK)
        SET State='dead',LeaseId=NULL,LeaseUntilUtc=NULL,CompletedAtUtc=@Now,LastErrorCode='OUTBOX_ATTEMPTS_EXHAUSTED'
        WHERE AttemptCount>=5 AND (State='pending' OR (State='leased' AND LeaseUntilUtc<=@Now));

        INSERT @Due
            SELECT TOP (@BatchSize) EventId
            FROM dbo.LabRequestOutbox WITH (UPDLOCK,HOLDLOCK)
            WHERE AttemptCount<5 AND ((State='pending' AND NextAttemptUtc<=@Now)
                OR (State='leased' AND LeaseUntilUtc<=@Now))
            ORDER BY NextAttemptUtc,EventId;
        -- Eligible rows are now locked. Give every claimed event its full lease interval.
        SET @Now=SYSUTCDATETIME();
        UPDATE o SET State='leased',AttemptCount=AttemptCount+1,LeaseId=NEWID(),LeaseUntilUtc=DATEADD(SECOND,@LeaseSeconds,@Now)
            OUTPUT inserted.EventId,inserted.LeaseId INTO @Claimed
            FROM dbo.LabRequestOutbox o JOIN @Due d ON d.EventId=o.EventId;
        INSERT @Result
        SELECT a.EventId,a.OrganizationId,a.ActorUserId,o.RecipientUserId,a.RequestId,
            'lab-request.'+a.ChangeType,a.CurrentState,TODATETIMEOFFSET(a.OccurredAtUtc,'+00:00'),a.CorrelationId,
            c.LeaseId,TODATETIMEOFFSET(o.LeaseUntilUtc,'+00:00'),o.AttemptCount,o.TraceParent
        FROM @Claimed c JOIN dbo.LabRequestAudit a ON a.EventId=c.EventId JOIN dbo.LabRequestOutbox o ON o.EventId=c.EventId;
        COMMIT TRANSACTION;
        SELECT * FROM @Result ORDER BY OccurredAtUtc,EventId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
