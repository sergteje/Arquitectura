-- Internal procedure invoked by the authorized create/update/submit mutation inside its existing transaction.
CREATE PROCEDURE dbo.sp_LabRequest_RecordChange
    @OrganizationId BIGINT, @RequestId BIGINT, @ActorUserId INT, @ChangeType VARCHAR(16),
    @PreviousState VARCHAR(16)=NULL, @PreviousVersion BINARY(8)=NULL, @PreviousLineCount INT=0,
    @CorrelationId VARCHAR(MAX)=NULL, @Recorded BIT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @Recorded=0;
    -- The caller must handle this Result by rolling back; never silently permit mutation without audit/outbox.
    IF @@TRANCOUNT<>1 OR XACT_STATE()<>1 RETURN;
    IF @ChangeType IS NULL OR @ChangeType NOT IN ('created','updated','submitted','approved','rejected','executed') OR @PreviousLineCount IS NULL OR @PreviousLineCount NOT BETWEEN 0 AND 50 RETURN;
    IF @CorrelationId IS NULL SET @CorrelationId=LOWER(REPLACE(CONVERT(VARCHAR(36),NEWID()),'-',''));
    IF DATALENGTH(@CorrelationId)<>32 OR @CorrelationId COLLATE Latin1_General_100_BIN2 LIKE '%[^a-fA-F0-9]%' RETURN;

    DECLARE @RecipientUserId INT,@CurrentState VARCHAR(16),@CurrentVersion BINARY(8),@CurrentLineCount INT;
    -- The recipient and after-image are derived from the persisted entity, never request arguments.
    SELECT @RecipientUserId=CreatedByUserId,@CurrentState=State,@CurrentVersion=Version
        FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
    IF @RecipientUserId IS NULL RETURN;
    SELECT @CurrentLineCount=COUNT(*) FROM dbo.LabRequestLines WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
    IF @CurrentLineCount NOT BETWEEN 1 AND 50 RETURN;

    DECLARE @EventId UNIQUEIDENTIFIER=NEWID(),@Now DATETIME2(7)=SYSUTCDATETIME();
    INSERT dbo.LabRequestAudit(EventId,OrganizationId,RequestId,ActorUserId,EntityType,ChangeType,
        PreviousState,CurrentState,PreviousVersion,CurrentVersion,PreviousLineCount,CurrentLineCount,CorrelationId,OccurredAtUtc)
        VALUES(@EventId,@OrganizationId,@RequestId,@ActorUserId,'lab-request',@ChangeType,
            @PreviousState,@CurrentState,@PreviousVersion,@CurrentVersion,@PreviousLineCount,@CurrentLineCount,@CorrelationId,@Now);
    INSERT dbo.LabRequestOutbox(EventId,RecipientUserId,State,AttemptCount,NextAttemptUtc)
        VALUES(@EventId,@RecipientUserId,'pending',0,@Now);
    SET @Recorded=1;
END;
