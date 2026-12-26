CREATE PROCEDURE dbo.sp_LabRequestImport_StorePreview
    @OrganizationId BIGINT, @ActorUserId INT, @PreviewId UNIQUEIDENTIFIER,
    @SourceSha256 VARBINARY(MAX), @SnapshotJson NVARCHAR(MAX), @RowCount INT, @HasErrors BIT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0, @Payload NVARCHAR(MAX)=NULL, @Active BIT;
        DECLARE @Now DATETIMEOFFSET(7)=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
        DECLARE @DocumentSha BINARY(32), @ExpiresAt DATETIMEOFFSET(7);

        -- Same organizational serialization boundary as request writes, role changes and document deletion.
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
        IF @Status=0 AND EXISTS(SELECT 1 FROM dbo.OrganizationSettings WHERE OrganizationId=@OrganizationId AND BranchId IS NULL AND ImportEnabled=0)
            SET @Status=21;

        -- Always lock source before preview; physical document cleanup can cascade-delete the preview.
        IF @Status=0
        BEGIN
            SELECT @DocumentSha=Sha256,@ExpiresAt=ExpiresAt FROM dbo.PrivateDocuments WITH (UPDLOCK,HOLDLOCK)
            WHERE Id=@PreviewId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId
                AND State=1 AND ContentType IN ('text/csv','application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
            SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
            IF @DocumentSha IS NULL OR @ExpiresAt<=@Now OR @SourceSha256 IS NULL OR DATALENGTH(@SourceSha256)<>32 OR @DocumentSha<>@SourceSha256
                SET @Status=3;
        END;

        IF @Status=0
        BEGIN
            IF EXISTS (
                SELECT 1 FROM dbo.LabRequestImportPreviews WITH (UPDLOCK,HOLDLOCK) WHERE PreviewId=@PreviewId)
            BEGIN
                -- The source id is the preview id. A retry never overwrites or extends its snapshot.
                SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
                IF @ExpiresAt<=@Now OR NOT EXISTS (
                    SELECT 1 FROM dbo.LabRequestImportPreviews
                    WHERE PreviewId=@PreviewId AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId
                        AND SourceSha256=@DocumentSha AND ExpiresAt>@Now)
                    SET @Status=3;
            END
            ELSE
            BEGIN
                IF @SnapshotJson IS NULL OR ISJSON(@SnapshotJson, ARRAY)<>1 OR DATALENGTH(@SnapshotJson)>12582912
                    OR @RowCount IS NULL OR @RowCount NOT BETWEEN 1 AND 500 OR @HasErrors IS NULL
                    SET @Status=4;
                -- Keep JSON parsing behind a separate successful validation branch. SQL boolean
                -- expression evaluation is not a guaranteed short circuit for malformed JSON.
                IF @Status=0
                BEGIN
                    IF (SELECT COUNT(*) FROM OPENJSON(@SnapshotJson))<>@RowCount
                        OR EXISTS(SELECT 1 FROM OPENJSON(@SnapshotJson) WHERE [type]<>5)
                        SET @Status=4;
                END;
                IF @Status=0
                BEGIN
                    IF EXISTS(SELECT 1 FROM OPENJSON(@SnapshotJson) r
                        WHERE JSON_QUERY(r.[value],'$.issues') IS NULL OR ISJSON(JSON_QUERY(r.[value],'$.issues'), ARRAY)<>1)
                        OR EXISTS(
                            SELECT 1 FROM OPENJSON(@SnapshotJson) r
                            CROSS APPLY OPENJSON(JSON_QUERY(r.[value],'$.issues')) issue
                            WHERE issue.[type]<>5 OR ISNULL(JSON_VALUE(CASE WHEN issue.[type]=5 THEN issue.[value] ELSE '{}' END,'$.severity'),'') NOT IN ('error','warning'))
                        OR @HasErrors<>CONVERT(BIT,CASE WHEN EXISTS(
                            SELECT 1 FROM OPENJSON(@SnapshotJson) r
                            CROSS APPLY OPENJSON(JSON_QUERY(r.[value],'$.issues')) issue
                            WHERE JSON_VALUE(CASE WHEN issue.[type]=5 THEN issue.[value] ELSE '{}' END,'$.severity')='error') THEN 1 ELSE 0 END)
                        SET @Status=4;
                END;
                SET @Now=TODATETIMEOFFSET(SYSUTCDATETIME(),'+00:00');
                IF @Status=0 AND @ExpiresAt<=@Now SET @Status=3;
                IF @Status=0
                    INSERT dbo.LabRequestImportPreviews(PreviewId,OrganizationId,OwnerUserId,SourceSha256,
                        SnapshotJson,DataRowCount,HasErrors,CreatedAt,ExpiresAt)
                        VALUES(@PreviewId,@OrganizationId,@ActorUserId,@DocumentSha,@SnapshotJson,@RowCount,@HasErrors,@Now,@ExpiresAt);
            END;
        END;

        IF @Status=0
            SELECT @Payload=(
                SELECT p.PreviewId AS previewId, CONVERT(VARCHAR(64),p.SourceSha256,2) AS sha256Hex,
                    p.ExpiresAt AS expiresAt, JSON_QUERY(p.SnapshotJson) AS rows,
                    CONVERT(BIT,CASE WHEN p.HasErrors=0 AND p.CommittedAt IS NULL THEN 1 ELSE 0 END) AS canCommit,
                    p.CommittedCount AS committedCount,p.CommittedAt AS committedAt
                FROM dbo.LabRequestImportPreviews p WHERE PreviewId=@PreviewId
                    AND OrganizationId=@OrganizationId AND OwnerUserId=@ActorUserId
                FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER);

        IF @Status=0 COMMIT TRANSACTION;
        ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
