CREATE PROCEDURE dbo.sp_LabRequest_Transition
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT,@Operation NVARCHAR(MAX),
    @IdempotencyKey NVARCHAR(MAX),@ExpectedVersion VARBINARY(MAX),
    @CorrelationId VARCHAR(MAX)=NULL,@EffectiveCorrelationId VARCHAR(32)=NULL OUTPUT, @TraceParent VARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @EffectiveCorrelationId=NULL;
    -- The application owns the exact single transaction. Never commit or roll back an outer
    -- transaction here; any expected failure is returned to the unit of work as a status.
    IF @@TRANCOUNT<>1 OR XACT_STATE()<>1
    BEGIN
        SELECT 9 AS Status,CAST(NULL AS NVARCHAR(MAX)) AS Payload;
        RETURN;
    END;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;

    DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,
        @Permission VARCHAR(64),@SourceState VARCHAR(16),@TargetState VARCHAR(16),@Op VARCHAR(32);
    SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
    IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
        SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
        WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
    ) SET @Status=1;
    IF @Status=0 AND (@RequestId IS NULL OR @RequestId<=0 OR @Operation IS NULL
        OR DATALENGTH(@Operation)<>2*LEN(@Operation)
        OR @Operation COLLATE Latin1_General_100_BIN2 NOT IN (N'approve',N'reject',N'execute')
        OR @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8
        OR @IdempotencyKey IS NULL OR DATALENGTH(@IdempotencyKey) NOT BETWEEN 2 AND 256
        OR DATALENGTH(@IdempotencyKey)<>2*LEN(@IdempotencyKey)
        OR TRANSLATE(@IdempotencyKey COLLATE Latin1_General_100_BIN2,
            N'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._:-',REPLICATE(N'x',66))
            COLLATE Latin1_General_100_BIN2 LIKE N'%[^x]%') SET @Status=4;
    IF @Status=0
    BEGIN
        SET @Op=CONVERT(VARCHAR(32),@Operation);
        SET @Permission=CASE WHEN @Op='execute' THEN 'requests.execute' ELSE 'requests.approve' END;
        SET @SourceState=CASE WHEN @Op='execute' THEN 'approved' ELSE 'submitted' END;
        SET @TargetState=CASE @Op WHEN 'approve' THEN 'approved' WHEN 'reject' THEN 'rejected' ELSE 'executed' END;
        IF NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode=@Permission)
            SET @Status=2;
    END;

    IF @Status=0
    BEGIN
        DECLARE @Key VARCHAR(128)=CONVERT(VARCHAR(128),@IdempotencyKey);
        DECLARE @Hash BINARY(32)=HASHBYTES('SHA2_256',CONVERT(BINARY(8),@RequestId)+CONVERT(BINARY(8),@ExpectedVersion));
        DECLARE @SavedHash BINARY(32),@Creator INT,@Submitter INT;
        SELECT @Creator=CreatedByUserId,
            @Submitter=COALESCE(SubmittedByUserId,CASE WHEN State='submitted' THEN UpdatedByUserId END)
            FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
        IF @Creator IS NULL SET @Status=3;
        ELSE IF @Op IN ('approve','reject') AND (@Creator=@ActorUserId OR @Submitter=@ActorUserId)
            SET @Status=5;
        IF @Status=0
        BEGIN
            SELECT @SavedHash=PayloadHash,@Payload=ResponseJson FROM dbo.LabRequestCommandReceipts
            WHERE OrganizationId=@OrganizationId AND ActorUserId=@ActorUserId AND Operation=@Op AND IdempotencyKey=@Key;
            IF @SavedHash IS NOT NULL AND @SavedHash<>@Hash
            BEGIN
                SET @Status=7;
                SET @Payload=NULL;
            END;
        END;

        -- The current permission and immutable separation checks also apply before an exact
        -- replay. Only a new mutation requires the source state and original CAS version.
        IF @Status=0 AND dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=2 SET @Status=2;
        IF @Status=0 AND @SavedHash IS NULL SET @Status=dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId);
        IF @Status=0 AND @SavedHash IS NULL AND dbo.fn_LabRequest_PricingComplete(@OrganizationId,@RequestId)=0 SET @Status=6;
        IF @Status=0 AND @SavedHash IS NULL
        BEGIN
            DECLARE @Now DATETIME2(7)=SYSUTCDATETIME();
            UPDATE dbo.LabRequests SET State=@TargetState,UpdatedByUserId=@ActorUserId,UpdatedAtUtc=@Now,
                SubmittedByUserId=COALESCE(SubmittedByUserId,@Submitter)
                WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND State=@SourceState AND Version=@ExpectedVersion;
            IF @@ROWCOUNT<>1 SET @Status=6;
            ELSE
            BEGIN
                DECLARE @BeforeCount INT=(SELECT COUNT(*) FROM dbo.LabRequestLines
                    WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId),@Recorded BIT;
                EXEC dbo.sp_LabRequest_RecordChange @OrganizationId,@RequestId,@ActorUserId,@TargetState,
                    @SourceState,@ExpectedVersion,@BeforeCount,@CorrelationId,@Recorded OUTPUT,@TraceParent;
                IF ISNULL(@Recorded,0)<>1 SET @Status=9;
                ELSE
                BEGIN
                    SET @Payload=(SELECT CONVERT(VARCHAR(20),r.OrganizationId) AS organizationId,
                        CONVERT(VARCHAR(20),r.RequestId) AS requestId,r.State AS state,
                        CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version,
                        CONVERT(VARCHAR(33),r.UpdatedAtUtc,126)+'Z' AS transitionedAtUtc
                        FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId AND r.RequestId=@RequestId
                        FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
                    INSERT dbo.LabRequestCommandReceipts(OrganizationId,ActorUserId,Operation,IdempotencyKey,RequestId,PayloadHash,ResponseJson,CreatedAtUtc)
                        VALUES(@OrganizationId,@ActorUserId,@Op,@Key,@RequestId,@Hash,@Payload,@Now);
                END;
            END;
        END;
        IF @Status=0
            SELECT @EffectiveCorrelationId=CorrelationId FROM dbo.LabRequestAudit
            WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND ChangeType=@TargetState;
    END;
    SELECT @Status AS Status,@Payload AS Payload;
END;
