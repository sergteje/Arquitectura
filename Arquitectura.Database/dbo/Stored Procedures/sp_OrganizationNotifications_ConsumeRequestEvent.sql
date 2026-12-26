CREATE PROCEDURE dbo.sp_OrganizationNotifications_ConsumeRequestEvent
    @EventId UNIQUEIDENTIFIER, @LeaseId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    -- Discover only the authoritative scope before the transaction, then acquire org lock FIRST
    -- and recheck all source metadata and current lease in the durable effect transaction.
    DECLARE @OrganizationId BIGINT;
    SELECT @OrganizationId=OrganizationId FROM dbo.LabRequestAudit WHERE EventId=@EventId;
    IF @OrganizationId IS NULL
    BEGIN
        SELECT 6 AS Status, CAST(NULL AS NVARCHAR(MAX)) AS Payload;
        RETURN;
    END;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT, @NowUtc DATETIME2(7),
            @RecipientUserId INT, @RequestId BIGINT, @KindCode VARCHAR(32), @Occurred DATETIME2(7), @OwnerUserId INT,
            @ActualLeaseId UNIQUEIDENTIFIER, @LeaseState VARCHAR(16), @LeaseUntilUtc DATETIME2(7), @ReceiptExists BIT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        SELECT @RecipientUserId=o.RecipientUserId, @RequestId=a.RequestId,
            @KindCode=CONCAT('lab-request.',a.ChangeType), @Occurred=a.OccurredAtUtc, @OwnerUserId=r.CreatedByUserId,
            @ActualLeaseId=o.LeaseId,@LeaseState=o.State,@LeaseUntilUtc=o.LeaseUntilUtc
        FROM dbo.LabRequestAudit a
        JOIN dbo.LabRequestOutbox o WITH (UPDLOCK,HOLDLOCK) ON o.EventId=a.EventId
        JOIN dbo.LabRequests r ON r.OrganizationId=a.OrganizationId AND r.RequestId=a.RequestId
        WHERE a.EventId=@EventId AND a.OrganizationId=@OrganizationId;
        IF @RecipientUserId IS NULL OR @LeaseId IS NULL OR @ActualLeaseId IS NULL OR @ActualLeaseId<>@LeaseId
            OR @LeaseState<>'leased' OR @LeaseUntilUtc IS NULL
            SET @Status=6; -- stale/missing lease
        ELSE IF @OwnerUserId<>@RecipientUserId OR @Active IS NULL SET @Status=7; -- corrupted authoritative source
        ELSE
        BEGIN
            SET @ReceiptExists=CASE WHEN EXISTS(SELECT 1 FROM dbo.OrganizationNotificationReceipts
                WHERE EventId=@EventId) THEN 1 ELSE 0 END;
            DECLARE @Grants TABLE(Code VARCHAR(64) COLLATE Latin1_General_100_BIN2 PRIMARY KEY);
            IF @ReceiptExists=0
                INSERT @Grants SELECT PermissionCode FROM dbo.fn_OrganizationPermissions(@OrganizationId,@RecipientUserId);
            -- Time is sampled only after all blocking source, receipt and grant reads.
            SET @NowUtc=SYSUTCDATETIME();
            IF @LeaseUntilUtc<=@NowUtc SET @Status=6;
            ELSE IF @ReceiptExists=1 SET @Payload=N'{"created":false}';
            ELSE IF @Active=0 OR NOT EXISTS(SELECT 1 FROM @Grants WHERE Code='notifications.read.own')
                OR NOT EXISTS(SELECT 1 FROM @Grants WHERE Code IN ('requests.read','requests.read.own'))
            BEGIN
                INSERT dbo.OrganizationNotificationReceipts(EventId,OrganizationId,RequestId,RecipientUserId,Outcome,RecordedAtUtc)
                    VALUES(@EventId,@OrganizationId,@RequestId,@RecipientUserId,'skipped',@NowUtc);
                SET @Payload=N'{"created":false}';
            END
            ELSE
            BEGIN
                INSERT dbo.OrganizationNotifications(OrganizationId,RecipientUserId,EventId,RequestId,KindCode,OccurredAtUtc)
                    VALUES(@OrganizationId,@RecipientUserId,@EventId,@RequestId,@KindCode,@Occurred);
                INSERT dbo.OrganizationNotificationReceipts(EventId,OrganizationId,RequestId,RecipientUserId,Outcome,RecordedAtUtc)
                    VALUES(@EventId,@OrganizationId,@RequestId,@RecipientUserId,'created',@NowUtc);
                -- Internal trusted result only. No notification or event payload leaves via SignalR.
                SET @Payload=(SELECT CAST(1 AS BIT) AS created,@OrganizationId AS organizationId,
                    @RecipientUserId AS recipientUserId FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
            END;
        END;
        -- If insertion itself waited until expiry, roll back the durable effect as well.
        IF @Status=0 AND @LeaseUntilUtc<=SYSUTCDATETIME()
        BEGIN
            SET @Status=6;
            SET @Payload=NULL;
        END;
        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
