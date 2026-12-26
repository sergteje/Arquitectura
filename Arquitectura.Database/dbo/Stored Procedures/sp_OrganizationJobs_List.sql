CREATE PROCEDURE dbo.sp_OrganizationJobs_List
    @StorageScope UNIQUEIDENTIFIER=NULL, @OrganizationId BIGINT, @OwnerUserId INT,
    @Page INT, @PageSize INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@Code INT=0,@TotalCount BIGINT=0,@Now DATETIMEOFFSET(7),
            @Mask TINYINT=0,@ReadDocs BIT=0,@WriteDocs BIT=0,@ReadJobs BIT=0,@ManageJobs BIT=0;
        DECLARE @Rows TABLE (
            Id UNIQUEIDENTIFIER NOT NULL,Kind VARCHAR(16) NOT NULL,State VARCHAR(16) NOT NULL,Format VARCHAR(4) NOT NULL,
            CreatedAt DATETIMEOFFSET(7) NOT NULL,ExpiresAt DATETIMEOFFSET(7) NULL,
            DownloadEligible BIT NOT NULL,ReadyExpiresAt DATETIMEOFFSET(7) NULL,CanCancel BIT NOT NULL,ErrorCode VARCHAR(64) NULL);
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Page IS NULL OR @Page NOT BETWEEN 1 AND 1000000 OR @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 100 SET @Code=3;
        ELSE IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@OwnerUserId AND m.IsActive=1 AND u.IsActive=1) SET @Code=1;
        ELSE
        BEGIN
            SELECT @ReadDocs=COALESCE(MAX(CASE WHEN PermissionCode='documents.read' THEN 1 ELSE 0 END),0),
                @WriteDocs=COALESCE(MAX(CASE WHEN PermissionCode='documents.write' THEN 1 ELSE 0 END),0),
                @ReadJobs=COALESCE(MAX(CASE WHEN PermissionCode='jobs.read' THEN 1 ELSE 0 END),0),
                @ManageJobs=COALESCE(MAX(CASE WHEN PermissionCode='jobs.manage' THEN 1 ELSE 0 END),0)
            FROM dbo.fn_OrganizationPermissions(@OrganizationId,@OwnerUserId);
            IF @ReadJobs=0 SET @Code=2;
            ELSE
            BEGIN
                SELECT @Mask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@OwnerUserId);
                -- Read model only: all rows are authorized and owner-scoped before count/page.
                -- PDF requires broad request read (not own-only), docs.read and this private store scope.
                IF @StorageScope IS NOT NULL AND (@Mask & 2)=2 AND @ReadDocs=1
                    INSERT @Rows(Id,Kind,State,Format,CreatedAt,ExpiresAt,DownloadEligible,ReadyExpiresAt,CanCancel,ErrorCode)
                    SELECT j.Id,'pdf-report',LOWER(j.State),'pdf',j.CreatedAt,j.ExpiresAt,
                        CASE WHEN j.State='Completed' AND d.Id IS NOT NULL THEN 1 ELSE 0 END,d.ExpiresAt,
                        CASE WHEN @ManageJobs=1 AND @WriteDocs=1 AND j.State IN ('Pending','Running') THEN 1 ELSE 0 END,
                        CASE WHEN j.State='Failed' THEN CASE WHEN j.ErrorCode COLLATE Latin1_General_100_BIN2 IN (
                            'PDF_JOB_NOT_AVAILABLE','PDF_JOB_TIMEOUT','PDF_JOB_EXHAUSTED','PDF_SOURCE_CHANGED',
                            'PDF_REPORT_INVALID','PDF_REPORT_FAILED','DOCUMENT_QUOTA','DOCUMENT_INVALID',
                            'DOCUMENT_NOT_AVAILABLE','DOCUMENT_STORAGE_FAILED','DATABASE_UNAVAILABLE','DATABASE_ERROR',
                            'ORGANIZATION_FORBIDDEN','ORGANIZATION_NOT_FOUND') THEN j.ErrorCode ELSE 'PDF_JOB_FAILED' END ELSE NULL END
                    FROM dbo.PdfReportJobs j
                    LEFT JOIN dbo.PrivateDocuments d ON j.State='Completed' AND d.Id=j.DocumentId
                        AND d.OrganizationId=j.OrganizationId AND d.OwnerUserId=j.OwnerUserId AND d.StorageScope=j.StorageScope AND d.State=1
                    WHERE j.OrganizationId=@OrganizationId AND j.OwnerUserId=@OwnerUserId AND j.StorageScope=@StorageScope
                        AND j.Id<>CONVERT(UNIQUEIDENTIFIER,'00000000-0000-0000-0000-000000000000')
                        AND j.State IN ('Pending','Running','Completed','Failed','Cancelled');

                -- Scoped grid status/download uses coverage of the original immutable demand:
                -- broad read covers own, and Notes demand requires current Notes grant. A more
                -- powerful grant never changes the already-produced file/mask. Exclude global Weather.
                IF @Mask<>0
                    INSERT @Rows(Id,Kind,State,Format,CreatedAt,ExpiresAt,DownloadEligible,ReadyExpiresAt,CanCancel,ErrorCode)
                    SELECT e.RequestId,'grid-export',CASE e.Status WHEN N'Processing' THEN 'running' ELSE LOWER(CONVERT(VARCHAR(16),e.Status)) END,
                        CONVERT(VARCHAR(4),e.Format),TODATETIMEOFFSET(CONVERT(DATETIME2(7),e.CreatedAt),'+00:00'),
                        TODATETIMEOFFSET(CONVERT(DATETIME2(7),e.ExpiresAt),'+00:00'),
                        CASE WHEN e.Status=N'Completed' AND e.FileName COLLATE Latin1_General_100_BIN2 =
                            N'LabRequests-'+LOWER(REPLACE(CONVERT(NVARCHAR(36),e.RequestId),N'-',N''))+N'.'+e.Format THEN 1 ELSE 0 END,
                        TODATETIMEOFFSET(CONVERT(DATETIME2(7),e.ExpiresAt),'+00:00'),0,
                        CASE WHEN e.Status=N'Failed' THEN 'EXPORT_FAILED' ELSE NULL END
                    FROM dbo.ExportRequests e
                    WHERE e.OrganizationId=@OrganizationId AND e.UserId=@OwnerUserId AND e.TableKey COLLATE Latin1_General_100_BIN2=N'LabRequests'
                        AND e.AccessMask IN (1,2,5,6) AND ((e.AccessMask & 2)=0 OR (@Mask & 2)=2)
                        AND ((e.AccessMask & 4)=0 OR (@Mask & 4)=4)
                        AND e.RequestId<>CONVERT(UNIQUEIDENTIFIER,'00000000-0000-0000-0000-000000000000')
                        AND e.Format IN (N'csv',N'xlsx') AND e.Status IN (N'Pending',N'Processing',N'Completed',N'Failed');
            END;
        END;
        -- Both feature snapshots and permission reads hold locks under SERIALIZABLE; sample
        -- time after every read has completed so an expiry during a lock wait is not disclosed.
        SET @Now=SYSUTCDATETIME();
        IF @Code=0 SELECT @TotalCount=COUNT_BIG(*) FROM @Rows WHERE ExpiresAt IS NULL OR ExpiresAt>@Now;
        DECLARE @Offset BIGINT=CASE WHEN @Page BETWEEN 1 AND 1000000 AND @PageSize BETWEEN 1 AND 100 THEN (CONVERT(BIGINT,@Page)-1)*@PageSize ELSE 0 END;
        DECLARE @Take INT=CASE WHEN @PageSize BETWEEN 1 AND 100 THEN @PageSize ELSE 1 END;
        SELECT @Code AS Code,@TotalCount AS TotalCount;
        SELECT Id,Kind,State,Format,CreatedAt,ExpiresAt,
            CAST(CASE WHEN DownloadEligible=1 AND ReadyExpiresAt>@Now THEN 1 ELSE 0 END AS BIT) AS CanDownload,
            CanCancel,CAST(0 AS BIT) AS CanRetry,ErrorCode
        FROM @Rows WHERE @Code=0 AND (ExpiresAt IS NULL OR ExpiresAt>@Now)
        ORDER BY CreatedAt DESC,Kind,Id OFFSET @Offset ROWS FETCH NEXT @Take ROWS ONLY;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
