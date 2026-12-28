CREATE PROCEDURE dbo.sp_LabRequest_Submit
    @OrganizationId BIGINT, @ActorUserId INT, @RequestId BIGINT, @IdempotencyKey NVARCHAR(MAX),
    @ExpectedVersion VARBINARY(MAX), @CorrelationId VARCHAR(MAX)=NULL, @EffectiveCorrelationId VARCHAR(32)=NULL OUTPUT, @TraceParent VARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @EffectiveCorrelationId=NULL;
    -- The caller owns exactly one transaction via IUnitOfWorkFactory.
    -- Fail closed before any writes if a caller violates the infrastructure contract.
    IF @@TRANCOUNT<>1 OR XACT_STATE()<>1
    BEGIN
        SELECT 9 AS Status, CAST(NULL AS NVARCHAR(MAX)) AS Payload;
        RETURN;
    END;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;

    DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT;
    SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
    IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
        SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
        WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
    ) SET @Status=1;
    IF @Status=0 AND (
        NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
        OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.write')
    ) SET @Status=2;
    IF @Status=0 AND (@RequestId IS NULL OR @RequestId<=0 OR @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8
        OR @IdempotencyKey IS NULL OR DATALENGTH(@IdempotencyKey) NOT BETWEEN 2 AND 256
        OR DATALENGTH(@IdempotencyKey)<>2*LEN(@IdempotencyKey)
        OR TRANSLATE(@IdempotencyKey COLLATE Latin1_General_100_BIN2,
            N'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._:-', REPLICATE(N'x',66))
            COLLATE Latin1_General_100_BIN2 LIKE N'%[^x]%'
        OR (@CorrelationId IS NOT NULL AND (DATALENGTH(@CorrelationId)<>32
            OR @CorrelationId COLLATE Latin1_General_100_BIN2 LIKE '%[^a-fA-F0-9]%'))) SET @Status=4;

    IF @Status=0
    BEGIN
        DECLARE @Key VARCHAR(128)=CONVERT(VARCHAR(128),@IdempotencyKey);
        -- Scope, actor, operation and key are part of the receipt identity. Hash only the
        -- fixed-width canonical request ID + original rowversion; hex casing is not content.
        DECLARE @Hash BINARY(32)=HASHBYTES('SHA2_256', CONVERT(BINARY(8),@RequestId)+CONVERT(BINARY(8),@ExpectedVersion));
        DECLARE @SavedHash BINARY(32);
        SELECT @SavedHash=PayloadHash,@Payload=ResponseJson FROM dbo.LabRequestCommandReceipts
            WHERE OrganizationId=@OrganizationId AND ActorUserId=@ActorUserId
              AND Operation='submit' AND IdempotencyKey=@Key;

        IF dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId)=2 SET @Status=2;
        IF @Status<>0 SET @Payload=NULL
        ELSE IF @SavedHash IS NOT NULL
        BEGIN
            -- Authorization was checked above, before disclosure of any previous result.
            IF @SavedHash<>@Hash
            BEGIN
                SET @Status=7;
                SET @Payload=NULL;
            END;
        END
        ELSE
        BEGIN
            SET @Status=dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId);
            IF @Status<>0 SET @Payload=NULL
            ELSE IF NOT EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId)
                SET @Status=3;
            -- Do not disclose sensitive field/schema details to a transition
            -- actor without Notes. First execution must preserve the invariant;
            -- an already authorized idempotent replay retains its receipt.
            ELSE IF dbo.fn_LabRequest_RequiredCustomValuesComplete(@OrganizationId,@RequestId)=0
                OR dbo.fn_LabRequest_PricingComplete(@OrganizationId,@RequestId)=0
                SET @Status=6;
            ELSE
            BEGIN
                DECLARE @Now DATETIME2(7)=SYSUTCDATETIME();
                UPDATE dbo.LabRequests SET State='submitted',SubmittedByUserId=@ActorUserId,UpdatedByUserId=@ActorUserId,UpdatedAtUtc=@Now
                    WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND State='draft' AND Version=@ExpectedVersion;
                IF @@ROWCOUNT<>1 SET @Status=6;
                ELSE
                BEGIN
                    DECLARE @FiscalYearId BIGINT,@IssuedNumber VARCHAR(19),@Ordinal INT,@Prefix VARCHAR(12);
                    SELECT @FiscalYearId=FiscalYearId FROM dbo.LabRequestWorkContexts
                        WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
                    -- A scoped request needs an explicitly configured series. Legacy unassigned
                    -- requests keep their existing behavior. No increment survives a failed unit of work.
                    IF @FiscalYearId IS NOT NULL
                    BEGIN
                        SELECT @Ordinal=LastIssued,@Prefix=Prefix FROM dbo.OrganizationDocumentSeries
                            WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND DocumentType='lab-request';
                        IF @Ordinal IS NULL OR @Ordinal>=999999 SET @Status=22;
                        ELSE
                        BEGIN
                            SET @Ordinal=@Ordinal+1;
                            SET @IssuedNumber=@Prefix+'-'+RIGHT('000000'+CONVERT(VARCHAR(6),@Ordinal),6);
                            UPDATE dbo.OrganizationDocumentSeries SET LastIssued=@Ordinal
                                WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND DocumentType='lab-request';
                            INSERT dbo.LabRequestNumbers(OrganizationId,RequestId,FiscalYearId,DocumentType,Ordinal,DocumentNumber)
                                VALUES(@OrganizationId,@RequestId,@FiscalYearId,'lab-request',@Ordinal,@IssuedNumber);
                        END;
                    END;
                    IF @Status=0
                    BEGIN
                    DECLARE @BeforeCount INT=(SELECT COUNT(*) FROM dbo.LabRequestLines
                        WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId),@Recorded BIT;
                    EXEC dbo.sp_LabRequest_RecordChange @OrganizationId,@RequestId,@ActorUserId,'submitted',
                        'draft',@ExpectedVersion,@BeforeCount,@CorrelationId,@Recorded OUTPUT,@TraceParent;
                    IF ISNULL(@Recorded,0)<>1 SET @Status=9;
                    ELSE
                    BEGIN
                    SET @Payload=(SELECT CONVERT(VARCHAR(20),r.OrganizationId) AS organizationId,
                        CONVERT(VARCHAR(20),r.RequestId) AS requestId,r.State AS state,
                        CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version,
                        CONVERT(VARCHAR(33),r.UpdatedAtUtc,126)+'Z' AS submittedAtUtc,@IssuedNumber AS documentNumber
                        FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId AND r.RequestId=@RequestId
                        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
                    INSERT dbo.LabRequestCommandReceipts(OrganizationId,ActorUserId,Operation,IdempotencyKey,RequestId,PayloadHash,ResponseJson,CreatedAtUtc)
                        VALUES(@OrganizationId,@ActorUserId,'submit',@Key,@RequestId,@Hash,@Payload,@Now);
                    END;
                    END;
                END;
            END;
        END;
    END;
    -- Resolve the committed event correlation inside the same authorized transaction, even
    -- for a replay. Receipts predating LAB-09 have no audit row and intentionally return NULL.
    IF @Status=0
        SELECT @EffectiveCorrelationId=CorrelationId FROM dbo.LabRequestAudit
        WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND ChangeType='submitted';
    -- No nested transaction control here. Unexpected SQL failures reach Result.TryAsync;
    -- expected failures are rolled back by the outer unit of work.
    SELECT @Status AS Status, @Payload AS Payload;
END;
