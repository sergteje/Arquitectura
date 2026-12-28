CREATE PROCEDURE dbo.sp_LabRequestImport_Commit
    @OrganizationId BIGINT, @ActorUserId INT, @PreviewId UNIQUEIDENTIFIER, @TraceParent VARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@AuditCorrelation VARCHAR(32)=NULL;
        DECLARE @Now DATETIMEOFFSET(7)=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
        DECLARE @DocumentSha BINARY(32),@SnapshotJson NVARCHAR(MAX),@RowCount INT,@HasErrors BIT,
                @CommittedAt DATETIMEOFFSET(7),@CommittedCount INT,@DocumentExpiresAt DATETIMEOFFSET(7),@PreviewExpiresAt DATETIMEOFFSET(7);

        -- Current grants are checked even on receipt replay; a preview is not an authorization grant.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        IF @Status=0 AND (
            NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.read')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.write')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='requests.notes.read')
            OR NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId) WHERE PermissionCode='documents.read'))
            SET @Status=2;

        -- Lock the current ready source first so cleanup/deletion cannot race the confirmation.
        IF @Status=0
        BEGIN
            SELECT @DocumentSha=Sha256,@DocumentExpiresAt=ExpiresAt FROM dbo.PrivateDocuments WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@PreviewId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId
                AND State=1 AND ContentType IN ('text/csv','application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
            SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
            IF @DocumentSha IS NULL OR @DocumentExpiresAt<=@Now SET @Status=3;
        END;
        IF @Status=0
        BEGIN
            SELECT @SnapshotJson=SnapshotJson,@RowCount=DataRowCount,@HasErrors=HasErrors,
                @CommittedAt=CommittedAt,@CommittedCount=CommittedCount,@PreviewExpiresAt=ExpiresAt
            FROM dbo.LabRequestImportPreviews WITH (UPDLOCK,HOLDLOCK)
            WHERE PreviewId=@PreviewId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId
                AND SourceSha256=@DocumentSha;
            SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
            IF @SnapshotJson IS NULL OR @DocumentExpiresAt<=@Now OR @PreviewExpiresAt<=@Now SET @Status=3;
            ELSE IF @HasErrors=1 SET @Status=5;
        END;

        -- Idempotency: the immutable preview row is the receipt key. Only an uncommitted valid
        -- snapshot enters the write transaction; receipt and all requests/lines commit together.
        IF @Status=0 AND @CommittedAt IS NULL
        BEGIN
            -- A fixed CSV/XLSX template cannot populate active required
            -- custom definitions. Recheck under the same org lock; an
            -- authorized already-committed replay still returns its receipt.
            IF EXISTS(SELECT 1 FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId AND BranchId IS NULL AND ImportEnabled=0)
                SET @Status=21;
            IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.LabRequestCustomFields WHERE OrganizationId=@OrganizationId AND IsActive=1 AND IsRequired=1)
                SET @Status=20;
            DECLARE @Rows TABLE (RowNumber INT NOT NULL PRIMARY KEY, Subject NVARCHAR(200) NOT NULL,
                Notes NVARCHAR(1000) NULL, LineText NVARCHAR(200) NOT NULL);

            IF @Status=0 AND (ISJSON(@SnapshotJson, ARRAY)<>1 OR @RowCount NOT BETWEEN 1 AND 500)
                SET @Status=4;
            IF @Status=0
            BEGIN
                IF (SELECT COUNT(*) FROM OPENJSON(@SnapshotJson))<>@RowCount
                    OR EXISTS(SELECT 1 FROM OPENJSON(@SnapshotJson) WHERE [type]<>5)
                    SET @Status=4;
            END;

            -- Validate before narrowing nvarchar fields; never truncate, silently omit a row or
            -- treat nontext JSON as valid text. The application cannot submit rows to commit.
            IF @Status=0
            BEGIN
                IF EXISTS (
                SELECT 1 FROM OPENJSON(@SnapshotJson) r
                CROSS APPLY OPENJSON(r.[value]) WITH (
                    RowNumber NVARCHAR(MAX) '$.rowNumber',
                    Subject NVARCHAR(MAX) '$.subject',
                    Notes NVARCHAR(MAX) '$.notes',
                    LineText NVARCHAR(MAX) '$.line',
                    Issues NVARCHAR(MAX) '$.issues' AS JSON) v
                WHERE TRY_CONVERT(INT,v.RowNumber) IS NULL OR TRY_CONVERT(INT,v.RowNumber) NOT BETWEEN 2 AND 501
                    OR v.Subject IS NULL OR LEN(LTRIM(RTRIM(v.Subject)))=0 OR DATALENGTH(v.Subject)>400
                    OR DATALENGTH(v.Notes)>2000
                    OR v.LineText IS NULL OR LEN(LTRIM(RTRIM(v.LineText)))=0 OR DATALENGTH(v.LineText)>400
                    OR NOT EXISTS(SELECT 1 FROM OPENJSON(r.[value]) f WHERE f.[key]='subject' AND f.[type]=1)
                    OR NOT EXISTS(SELECT 1 FROM OPENJSON(r.[value]) f WHERE f.[key]='notes' AND f.[type] IN (0,1))
                    OR NOT EXISTS(SELECT 1 FROM OPENJSON(r.[value]) f WHERE f.[key]='line' AND f.[type]=1)
                    OR v.Issues IS NULL OR ISJSON(v.Issues, ARRAY)<>1
                    OR EXISTS(SELECT 1 FROM OPENJSON(v.Issues) issue WHERE issue.[type]<>5 OR ISNULL(JSON_VALUE(CASE WHEN issue.[type]=5 THEN issue.[value] ELSE '{}' END,'$.severity'),'')<>'warning'))
                    SET @Status=4;
            END;
            IF @Status=0
            BEGIN
                IF EXISTS (
                SELECT TRY_CONVERT(INT,JSON_VALUE([value],'$.rowNumber'))
                FROM OPENJSON(@SnapshotJson)
                GROUP BY TRY_CONVERT(INT,JSON_VALUE([value],'$.rowNumber')) HAVING COUNT(*)<>1)
                SET @Status=4;
            END;

            IF @Status=0
            BEGIN
                INSERT @Rows(RowNumber,Subject,Notes,LineText)
                SELECT v.RowNumber,v.Subject,v.Notes,v.LineText FROM OPENJSON(@SnapshotJson) r
                CROSS APPLY OPENJSON(r.[value]) WITH (
                    RowNumber INT '$.rowNumber',Subject NVARCHAR(200) '$.subject',
                    Notes NVARCHAR(1000) '$.notes',LineText NVARCHAR(200) '$.line') v;
                IF @@ROWCOUNT<>@RowCount SET @Status=4;
            END;

            IF @Status=0
            BEGIN
                DECLARE @Previous INT=0,@Next INT,@RequestId BIGINT,@Written INT=0;
                -- One server-generated correlation links all records created by this import.
                SET @AuditCorrelation=REPLACE(CONVERT(VARCHAR(36),NEWID()),'-','');
                DECLARE @Recorded BIT;
                SELECT @Next=MIN(RowNumber) FROM @Rows WHERE RowNumber>@Previous;
                WHILE @Next IS NOT NULL AND @Status=0
                BEGIN
                    INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                        SELECT @OrganizationId,Subject,Notes,'draft',@ActorUserId,@ActorUserId,CONVERT(DATETIME2(7),@Now),CONVERT(DATETIME2(7),@Now)
                        FROM @Rows WHERE RowNumber=@Next;
                    SET @RequestId=CONVERT(BIGINT,SCOPE_IDENTITY());
                    INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text])
                        SELECT @OrganizationId,@RequestId,1,LineText FROM @Rows WHERE RowNumber=@Next;
                    SET @Recorded=0;
                    EXEC dbo.sp_LabRequest_RecordChange @OrganizationId,@RequestId,@ActorUserId,'created',
                        NULL,NULL,0,@AuditCorrelation,@Recorded OUTPUT,@TraceParent;
                    IF ISNULL(@Recorded,0)<>1 SET @Status=9;
                    ELSE SET @Written+=1;
                    SET @Previous=@Next;
                    SELECT @Next=MIN(RowNumber) FROM @Rows WHERE RowNumber>@Previous;
                END;
                IF @Status=0 AND @Written<>@RowCount SET @Status=4;

                -- Expiration may have elapsed during a large batch even though deletion could not race it.
                SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
                IF @Status=0 AND (@DocumentExpiresAt<=@Now OR @PreviewExpiresAt<=@Now) SET @Status=3;
                IF @Status=0
                BEGIN
                    UPDATE dbo.LabRequestImportPreviews SET CommittedAt=@Now,CommittedCount=@Written
                    WHERE PreviewId=@PreviewId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId AND CommittedAt IS NULL;
                    IF @@ROWCOUNT<>1 SET @Status=4;
                    ELSE SELECT @CommittedAt=@Now,@CommittedCount=@Written;
                END;
            END;
        END;

        IF @Status=0
            SELECT @Payload=(SELECT @PreviewId AS previewId,@CommittedCount AS requestCount,@CommittedAt AS committedAt
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload,CASE WHEN @Status=0 THEN @AuditCorrelation ELSE NULL END AS AuditCorrelation;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
