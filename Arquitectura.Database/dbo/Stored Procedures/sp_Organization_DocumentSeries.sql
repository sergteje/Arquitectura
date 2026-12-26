CREATE PROCEDURE dbo.sp_Organization_DocumentSeries
    @OrganizationId BIGINT,@ActorUserId INT,@FiscalYearId BIGINT,
    @Write BIT=0,@Prefix NVARCHAR(MAX)=NULL,@ExpectedVersion VARBINARY(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@Version BINARY(8)=0x0000000000000000,
            @ExistingPrefix VARCHAR(12),@LastIssued INT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
            SET @Status=1;
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='organizations.roles.manage') SET @Status=2;
        IF @Status=0 AND NOT EXISTS(SELECT 1 FROM dbo.OrganizationFiscalYears WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId)
            SET @Status=3;
        IF @Status=0 AND @Write=1 AND (@Prefix IS NULL OR LEN(@Prefix) NOT BETWEEN 1 AND 12 OR DATALENGTH(@Prefix)<>2*LEN(@Prefix)
            OR CONVERT(VARBINARY(MAX),TRANSLATE(@Prefix COLLATE Latin1_General_100_BIN2,N'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-',REPLICATE(N'x',37)))
                <>CONVERT(VARBINARY(MAX),REPLICATE(N'x',LEN(@Prefix)))
            OR NOT (UNICODE(LEFT(@Prefix,1)) BETWEEN 65 AND 90 OR UNICODE(LEFT(@Prefix,1)) BETWEEN 48 AND 57)
            OR @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion)<>8)
            SET @Status=4;
        IF @Status=0
        BEGIN
            SELECT @Version=Version,@ExistingPrefix=Prefix,@LastIssued=LastIssued FROM dbo.OrganizationDocumentSeries
            WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND DocumentType='lab-request';
            IF @Write=1
            BEGIN
                IF @ExpectedVersion<>@Version OR @LastIssued<>0 SET @Status=5;
                ELSE
                BEGIN
                    IF @ExistingPrefix IS NULL INSERT dbo.OrganizationDocumentSeries(OrganizationId,FiscalYearId,DocumentType,Prefix)
                        VALUES(@OrganizationId,@FiscalYearId,'lab-request',@Prefix);
                    ELSE UPDATE dbo.OrganizationDocumentSeries SET Prefix=@Prefix
                        WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND DocumentType='lab-request';
                    SELECT @Version=Version,@ExistingPrefix=Prefix,@LastIssued=LastIssued FROM dbo.OrganizationDocumentSeries
                        WHERE OrganizationId=@OrganizationId AND FiscalYearId=@FiscalYearId AND DocumentType='lab-request';
                END;
            END;
            IF @Status=0 SET @Payload=(SELECT CONVERT(VARCHAR(20),@FiscalYearId) AS fiscalYearId,
                @ExistingPrefix AS prefix,@LastIssued AS lastIssued,CONVERT(VARCHAR(16),@Version,2) AS version
                FOR JSON PATH,INCLUDE_NULL_VALUES,WITHOUT_ARRAY_WRAPPER);
        END;
        IF @Status=0 COMMIT TRANSACTION; ELSE ROLLBACK TRANSACTION;
        SELECT @Status AS Status,@Payload AS Payload;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
