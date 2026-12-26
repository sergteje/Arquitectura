CREATE PROCEDURE dbo.sp_LabRequest_Save
    @OrganizationId BIGINT, @ActorUserId INT, @RequestId BIGINT=NULL, @ExpectedVersion VARBINARY(MAX)=NULL,
    @Subject NVARCHAR(MAX), @Notes NVARCHAR(MAX)=NULL, @LinesJson NVARCHAR(MAX), @CorrelationId VARCHAR(MAX)=NULL,
    @ExpectedCustomSchemaVersion VARBINARY(MAX)=NULL, @CustomValuesJson NVARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT;
        -- Same organizational serialization boundary as RBAC readers and mutations.
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        )
            SET @Status=1;
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='requests.write') SET @Status=2;
        -- Write authorization does not imply read authorization. No sensitive payload is returned
        -- to an actor who could not read this aggregate through the GET route.
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='requests.read') SET @Status=2;
        -- A caller who cannot read Notes must not overwrite or receive the protected field.
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='requests.notes.read') SET @Status=2;
        -- Unicode whitespace set used by .NET string.IsNullOrWhiteSpace.
        DECLARE @Whitespace NVARCHAR(32)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)
            +NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)
            +NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)
            +NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
        IF @Status=0 AND (@Subject IS NULL OR LEN(TRIM(@Whitespace FROM @Subject))=0 OR DATALENGTH(@Subject)>400
            OR DATALENGTH(@Notes)>2000 OR @LinesJson IS NULL OR DATALENGTH(@LinesJson)>160000
            OR ISJSON(@LinesJson, ARRAY)<>1 OR (@CorrelationId IS NOT NULL AND
                (DATALENGTH(@CorrelationId)<>32 OR @CorrelationId COLLATE Latin1_General_100_BIN2 LIKE '%[^a-fA-F0-9]%'))
            OR (@RequestId IS NULL AND @ExpectedVersion IS NOT NULL)
            OR (@RequestId IS NOT NULL AND (@RequestId<=0 OR @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8)))
            SET @Status=4;

        DECLARE @InputLines TABLE (LineNumber INT PRIMARY KEY, LineText NVARCHAR(200) NOT NULL);
        IF @Status=0
        BEGIN
            IF (SELECT COUNT(*) FROM OPENJSON(@LinesJson)) NOT BETWEEN 1 AND 50 OR EXISTS (
                SELECT 1 FROM OPENJSON(@LinesJson)
                WHERE [type]<>1 OR LEN(TRIM(@Whitespace FROM [value]))=0 OR DATALENGTH([value])>400)
                SET @Status=4;
            ELSE INSERT @InputLines SELECT CONVERT(INT,[key])+1,CONVERT(NVARCHAR(200),[value]) FROM OPENJSON(@LinesJson);
        END;

        IF @Status=0 AND @RequestId IS NOT NULL AND NOT EXISTS(
            SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId)
            SET @Status=3;
        IF @Status=0 AND @RequestId IS NOT NULL SET @Status=dbo.fn_LabRequestWorkContextStatus(@OrganizationId,@ActorUserId,@RequestId);
        IF @Status=0
        BEGIN
            DECLARE @Now DATETIME2(7)=SYSUTCDATETIME(),@BeforeState VARCHAR(16)=NULL,@BeforeVersion BINARY(8)=NULL,
                @BeforeCount INT=0,@ChangeType VARCHAR(16)=CASE WHEN @RequestId IS NULL THEN 'created' ELSE 'updated' END;
            IF @RequestId IS NOT NULL
            BEGIN
                SELECT @BeforeState=State,@BeforeVersion=Version FROM dbo.LabRequests
                    WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
                SELECT @BeforeCount=COUNT(*) FROM dbo.LabRequestLines WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
            END;
            IF @RequestId IS NULL
            BEGIN
                INSERT dbo.LabRequests(OrganizationId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
                    VALUES(@OrganizationId,@Subject,@Notes,'draft',@ActorUserId,@ActorUserId,@Now,@Now);
                SET @RequestId=CONVERT(BIGINT,SCOPE_IDENTITY());
            END
            ELSE
            BEGIN
                UPDATE dbo.LabRequests SET Subject=@Subject,Notes=@Notes,UpdatedByUserId=@ActorUserId,UpdatedAtUtc=@Now
                    WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId AND State='draft' AND Version=@ExpectedVersion;
                IF @@ROWCOUNT<>1 SET @Status=6;
            END;
            IF @Status=0
            BEGIN
                DELETE dbo.LabRequestLines WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
                INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text])
                    SELECT @OrganizationId,@RequestId,LineNumber,LineText FROM @InputLines;
                -- Same transaction and organization lock as header/lines.
                -- A schema/value rejection rolls back before the audit/outbox.
                EXEC dbo.sp_LabRequest_SaveCustomValues @OrganizationId,@ActorUserId,@RequestId,
                    @ExpectedCustomSchemaVersion,@CustomValuesJson,@Status OUTPUT;
                IF @Status=0
                BEGIN
                DECLARE @Recorded BIT;
                EXEC dbo.sp_LabRequest_RecordChange @OrganizationId,@RequestId,@ActorUserId,@ChangeType,
                    @BeforeState,@BeforeVersion,@BeforeCount,@CorrelationId,@Recorded OUTPUT;
                IF ISNULL(@Recorded,0)<>1 SET @Status=9;
                ELSE SET @Payload=(
                SELECT CONVERT(VARCHAR(20),r.OrganizationId) AS organizationId,
                    CONVERT(VARCHAR(20),r.RequestId) AS requestId, r.Subject AS subject, r.Notes AS notes,
                    r.State AS state, CONVERT(VARCHAR(16),CONVERT(BINARY(8),r.Version),2) AS version,
                    CONVERT(VARCHAR(33),r.CreatedAtUtc,126)+'Z' AS createdAtUtc,
                    CONVERT(VARCHAR(33),r.UpdatedAtUtc,126)+'Z' AS updatedAtUtc,
                    JSON_QUERY(dbo.fn_LabRequest_CustomValuesJson(r.OrganizationId,r.RequestId)) AS customFields,
                    CAST(CASE WHEN dbo.fn_LabRequest_RequiredCustomValuesComplete(r.OrganizationId,r.RequestId)=1
                        THEN 1 ELSE 0 END AS BIT) AS canSubmit,
                    CAST(0 AS BIT) AS canApprove,CAST(0 AS BIT) AS canReject,CAST(0 AS BIT) AS canExecute,
                    JSON_QUERY(COALESCE((SELECT l.LineNumber AS lineNumber, l.[Text] AS [text]
                        FROM dbo.LabRequestLines l WHERE l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId
                        ORDER BY l.LineNumber FOR JSON PATH),N'[]')) AS lines
                FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId AND r.RequestId=@RequestId
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER);
                END;
            END;
        END;

        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status, @Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
