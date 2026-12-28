CREATE PROCEDURE dbo.sp_PdfReport_Create
    @StorageScope UNIQUEIDENTIFIER, @OrganizationId BIGINT, @OwnerUserId INT,
    @RequestId BIGINT, @Id UNIQUEIDENTIFIER, @Locale VARCHAR(5), @TraceParent VARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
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
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT, @Code INT=1, @SourceVersion BINARY(8);
        DECLARE @Now DATETIMEOFFSET(7), @Expires DATETIMEOFFSET(7);
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        SET @Now=SYSUTCDATETIME();

        IF @RequestId IS NULL OR @RequestId<=0 OR @Locale IS NULL OR @Locale NOT IN ('es-ES','en-US')
            SET @Code=3;
        ELSE IF @Active=1 AND EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='requests.read')
            AND EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId) WHERE PermissionCode='documents.write')
        BEGIN
            SELECT @SourceVersion=CONVERT(BINARY(8),Version) FROM dbo.LabRequests
                WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
            IF @SourceVersion IS NOT NULL
            BEGIN
                SET @Now=SYSUTCDATETIME();
                IF (SELECT COUNT_BIG(*) FROM dbo.PdfReportJobs WHERE OrganizationId=@OrganizationId AND ExpiresAt>@Now AND State IN ('Pending','Running'))>=20
                    OR (SELECT COUNT_BIG(*) FROM dbo.PdfReportJobs WHERE OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId AND ExpiresAt>@Now AND State IN ('Pending','Running'))>=5
                    OR (SELECT COUNT_BIG(*) FROM dbo.PdfReportJobs WHERE OrganizationId=@OrganizationId)>=500
                    OR (SELECT COUNT_BIG(*) FROM dbo.PdfReportJobs WHERE OrganizationId=@OrganizationId AND OwnerUserId=@OwnerUserId)>=100
                    SET @Code=2;
                ELSE
                BEGIN
                    SET @Now=SYSUTCDATETIME();
                    SET @Expires=DATEADD(HOUR,24,@Now);
                    INSERT dbo.PdfReportJobs(Id,StorageScope,OrganizationId,OwnerUserId,RequestId,SourceVersion,Locale,
                        State,AttemptCount,DispatchAfter,CreatedAt,ExpiresAt,TraceParent)
                        VALUES(@Id,@StorageScope,@OrganizationId,@OwnerUserId,@RequestId,@SourceVersion,@Locale,
                            'Pending',0,@Now,@Now,@Expires,@TraceParent);
                    SET @Code=0;
                END;
            END;
        END;
        COMMIT TRANSACTION;
        SELECT @Code AS Code,@SourceVersion AS SourceVersion,@Now AS CreatedAt,@Expires AS ExpiresAt;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
