CREATE PROCEDURE dbo.sp_LabRequest_CustomFields_Save
    @OrganizationId BIGINT, @ActorUserId INT, @FieldId BIGINT=NULL, @ExpectedSchemaVersion VARBINARY(MAX),
    @Label NVARCHAR(MAX), @FieldType NVARCHAR(MAX), @IsRequired BIT, @IsActive BIT, @OptionsJson NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status INT=0,@Payload NVARCHAR(MAX)=NULL,@Active BIT,@Version BINARY(8)=0x0000000000000000,
            @OldType VARCHAR(8),@OldActive BIT;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
        ) SET @Status=1;
        IF @Status=0 AND NOT EXISTS (SELECT 1 FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
            WHERE PermissionCode='requests.customFields.manage') SET @Status=2;

        DECLARE @Whitespace NVARCHAR(32)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)
            +NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)
            +NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)
            +NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
        IF @Status=0 AND (@ExpectedSchemaVersion IS NULL OR DATALENGTH(@ExpectedSchemaVersion)<>8
            OR @Label IS NULL OR DATALENGTH(@Label)>240 OR LEN(TRIM(@Whitespace FROM @Label))=0
            OR @FieldType IS NULL OR DATALENGTH(@FieldType)<>2*LEN(@FieldType)
            OR @FieldType COLLATE Latin1_General_100_BIN2 NOT IN ('text','decimal','boolean','date','enum')
            OR @IsRequired IS NULL OR @IsActive IS NULL
            OR (@FieldId IS NULL AND @IsActive=0) OR (@FieldId IS NOT NULL AND @FieldId<=0)
            OR @OptionsJson IS NULL OR DATALENGTH(@OptionsJson)>40000 OR ISJSON(@OptionsJson, ARRAY)<>1)
            SET @Status=21;

        IF @Status=0
        BEGIN
            SELECT @Version=Version FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId;
            IF @Version<>@ExpectedSchemaVersion SET @Status=20;
        END;

        IF @Status=0 AND @FieldId IS NOT NULL
        BEGIN
            SELECT @OldType=FieldType,@OldActive=IsActive FROM dbo.LabRequestCustomFields
                WHERE OrganizationId=@OrganizationId AND FieldId=@FieldId;
            IF @OldType IS NULL SET @Status=22;
            ELSE IF @OldType COLLATE Latin1_General_100_BIN2<>@FieldType COLLATE Latin1_General_100_BIN2 SET @Status=21;
        END;

        DECLARE @RawOptions TABLE ([Ordinal] INT PRIMARY KEY,[Code] NVARCHAR(MAX),[Label] NVARCHAR(MAX));
        DECLARE @Options TABLE ([Code] VARCHAR(32) COLLATE Latin1_General_100_BIN2 PRIMARY KEY,[Label] NVARCHAR(120));
        IF @Status=0
        BEGIN
            DECLARE @OptionCount INT=(SELECT COUNT(*) FROM OPENJSON(@OptionsJson));
            IF (@FieldType='enum' AND @OptionCount NOT BETWEEN 1 AND 20)
                OR (@FieldType<>'enum' AND @OptionCount<>0)
                OR EXISTS (SELECT 1 FROM OPENJSON(@OptionsJson) WHERE [type]<>5)
                SET @Status=21;
            ELSE IF EXISTS (
                SELECT 1 FROM OPENJSON(@OptionsJson) o
                OUTER APPLY (SELECT COUNT(*) AS Total,
                    SUM(CASE WHEN p.[key] COLLATE Latin1_General_100_BIN2='code' AND DATALENGTH(p.[key])=8 AND p.[type]=1 THEN 1 ELSE 0 END) AS CodeCount,
                    SUM(CASE WHEN p.[key] COLLATE Latin1_General_100_BIN2='label' AND DATALENGTH(p.[key])=10 AND p.[type]=1 THEN 1 ELSE 0 END) AS LabelCount
                    FROM OPENJSON(o.[value]) p) p
                WHERE p.Total<>2 OR p.CodeCount<>1 OR p.LabelCount<>1)
                SET @Status=21;
            ELSE
            BEGIN
                INSERT @RawOptions
                    SELECT CONVERT(INT,o.[key]),JSON_VALUE(o.[value],'$.code'),JSON_VALUE(o.[value],'$.label')
                    FROM OPENJSON(@OptionsJson) o;
                IF EXISTS (SELECT 1 FROM @RawOptions WHERE [Code] IS NULL OR LEN([Code]) NOT BETWEEN 1 AND 32
                    OR DATALENGTH([Code])<>2*LEN([Code]) OR [Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '[A-Za-z0-9]%'
                    OR [Code] COLLATE Latin1_General_100_BIN2 LIKE '%[^A-Za-z0-9_-]%'
                    OR [Label] IS NULL OR DATALENGTH([Label])>240 OR LEN(TRIM(@Whitespace FROM [Label]))=0)
                    OR EXISTS (SELECT [Code] COLLATE Latin1_General_100_CI_AS FROM @RawOptions
                        GROUP BY [Code] COLLATE Latin1_General_100_CI_AS HAVING COUNT(*)>1)
                    SET @Status=21;
                ELSE INSERT @Options SELECT CONVERT(VARCHAR(32),[Code]),CONVERT(NVARCHAR(120),[Label]) FROM @RawOptions;
            END;
        END;

        -- Enum option identity is immutable on update; only labels may change.
        IF @Status=0 AND @FieldId IS NOT NULL AND (
            EXISTS(SELECT [Code] FROM @Options EXCEPT SELECT OptionCode FROM dbo.LabRequestCustomOptions
                WHERE OrganizationId=@OrganizationId AND FieldId=@FieldId)
            OR EXISTS(SELECT OptionCode FROM dbo.LabRequestCustomOptions
                WHERE OrganizationId=@OrganizationId AND FieldId=@FieldId EXCEPT SELECT [Code] FROM @Options))
            SET @Status=21;

        IF @Status=0 AND (
            (@FieldId IS NULL AND (SELECT COUNT(*) FROM dbo.LabRequestCustomFields WHERE OrganizationId=@OrganizationId)>=32)
            OR (@IsActive=1 AND (@FieldId IS NULL OR @OldActive=0)
                AND (SELECT COUNT(*) FROM dbo.LabRequestCustomFields WHERE OrganizationId=@OrganizationId AND IsActive=1)>=16))
            SET @Status=23;

        -- Required-field introduction/reactivation must preserve every persisted record.
        -- Under the same org lock, save/import/submit cannot race this invariant.
        IF @Status=0 AND @IsActive=1 AND @IsRequired=1 AND EXISTS (
            SELECT 1 FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId
            AND NOT EXISTS(SELECT 1 FROM dbo.LabRequestCustomValues v
                WHERE v.OrganizationId=r.OrganizationId AND v.RequestId=r.RequestId AND v.FieldId=@FieldId
                  AND (v.FieldType<>'text' OR LEN(TRIM(@Whitespace FROM v.TextValue))>0)))
            SET @Status=20;

        IF @Status=0
        BEGIN
            DECLARE @Now DATETIME2(7)=SYSUTCDATETIME();
            IF NOT EXISTS(SELECT 1 FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId)
                INSERT dbo.LabRequestCustomSchemas(OrganizationId,UpdatedAtUtc) VALUES(@OrganizationId,@Now);
            ELSE UPDATE dbo.LabRequestCustomSchemas SET UpdatedAtUtc=@Now WHERE OrganizationId=@OrganizationId;

            IF @FieldId IS NULL
            BEGIN
                INSERT dbo.LabRequestCustomFields(OrganizationId,[Label],FieldType,IsRequired,IsActive)
                    VALUES(@OrganizationId,@Label,@FieldType,@IsRequired,@IsActive);
                SET @FieldId=CONVERT(BIGINT,SCOPE_IDENTITY());
                INSERT dbo.LabRequestCustomOptions(OrganizationId,FieldId,FieldType,OptionCode,[Label])
                    SELECT @OrganizationId,@FieldId,'enum',[Code],[Label] FROM @Options;
            END
            ELSE
            BEGIN
                UPDATE dbo.LabRequestCustomFields SET [Label]=@Label,IsRequired=@IsRequired,IsActive=@IsActive
                    WHERE OrganizationId=@OrganizationId AND FieldId=@FieldId;
                UPDATE o SET [Label]=i.[Label] FROM dbo.LabRequestCustomOptions o
                    JOIN @Options i ON i.[Code]=o.OptionCode
                    WHERE o.OrganizationId=@OrganizationId AND o.FieldId=@FieldId;
            END;

            SELECT @Version=Version FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId;
            SET @Payload=(SELECT CONVERT(VARCHAR(16),@Version,2) AS schemaVersion,
                CONVERT(VARCHAR(20),@FieldId) AS fieldId FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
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
