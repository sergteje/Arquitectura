-- Internal procedure invoked by the authorized create/update/submit mutation inside its existing transaction.
CREATE PROCEDURE dbo.sp_LabRequest_RecordChange
    @OrganizationId BIGINT, @RequestId BIGINT, @ActorUserId INT, @ChangeType VARCHAR(16),
    @PreviousState VARCHAR(16)=NULL, @PreviousVersion BINARY(8)=NULL, @PreviousLineCount INT=0,
    @CorrelationId VARCHAR(MAX)=NULL, @Recorded BIT OUTPUT, @TraceParent VARCHAR(MAX)=NULL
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

    -- Trace metadata is optional and cannot reject a functional mutation.
    -- Validate before narrowing, including the two nonzero W3C identifiers.
    IF @TraceParent IS NOT NULL AND (
        DATALENGTH(@TraceParent)<>55 OR DATALENGTH(RTRIM(@TraceParent))<>55
        OR TRY_CONVERT(VARBINARY(16),SUBSTRING(@TraceParent,4,32),2) IS NULL
        OR TRY_CONVERT(VARBINARY(8),SUBSTRING(@TraceParent,37,16),2) IS NULL
        OR TRY_CONVERT(VARBINARY(1),RIGHT(@TraceParent,2),2) IS NULL
        OR LEFT(@TraceParent,3) COLLATE Latin1_General_100_BIN2<>'00-'
        OR SUBSTRING(@TraceParent,36,1)<>'-' OR SUBSTRING(@TraceParent,53,1)<>'-'
        OR SUBSTRING(@TraceParent,4,32) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR SUBSTRING(@TraceParent,37,16) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR RIGHT(@TraceParent,2) COLLATE Latin1_General_100_BIN2 LIKE '%[^a-f0-9]%'
        OR SUBSTRING(@TraceParent,4,32)=REPLICATE('0',32)
        OR SUBSTRING(@TraceParent,37,16)=REPLICATE('0',16))
        SET @TraceParent=NULL;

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
    INSERT dbo.LabRequestOutbox(EventId,RecipientUserId,State,AttemptCount,NextAttemptUtc,TraceParent)
        VALUES(@EventId,@RecipientUserId,'pending',0,@Now,@TraceParent);
    SET @Recorded=1;
END;
