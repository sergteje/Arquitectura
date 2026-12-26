CREATE PROCEDURE dbo.sp_LabRequest_SaveCustomValues
    @OrganizationId BIGINT,@ActorUserId INT,@RequestId BIGINT,
    @ExpectedSchemaVersion VARBINARY(MAX)=NULL,@ValuesJson NVARCHAR(MAX)=NULL,
    @Status INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET @Status=0;

    -- This helper never commits independently. The caller must roll back the
    -- aggregate header, lines, custom values and audit/outbox on any nonzero status.
    IF @@TRANCOUNT<>1 OR XACT_STATE()<>1
    BEGIN
        SET @Status=24;
        RETURN;
    END;
    DECLARE @Active BIT,@Version BINARY(8)=0x0000000000000000;
    SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
    IF @Active IS NULL OR @Active=0 OR NOT EXISTS (
        SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
        WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1
    )
    BEGIN SET @Status=1;RETURN;END;
    IF (SELECT COUNT(*) FROM dbo.fn_OrganizationPermissions(@OrganizationId,@ActorUserId)
        WHERE PermissionCode IN ('requests.read','requests.write','requests.notes.read'))<>3
    BEGIN SET @Status=2;RETURN;END;
    IF NOT EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId)
    BEGIN SET @Status=3;RETURN;END;

    -- Legacy clients remain valid when there are no active definitions.
    IF @ExpectedSchemaVersion IS NULL AND @ValuesJson IS NULL
        AND NOT EXISTS(SELECT 1 FROM dbo.LabRequestCustomFields WHERE OrganizationId=@OrganizationId AND IsActive=1)
        RETURN;
    IF @ExpectedSchemaVersion IS NULL OR DATALENGTH(@ExpectedSchemaVersion)<>8
        OR @ValuesJson IS NULL OR DATALENGTH(@ValuesJson)>128000 OR ISJSON(@ValuesJson,ARRAY)<>1
    BEGIN SET @Status=21;RETURN;END;
    SELECT @Version=Version FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId;
    IF @Version<>@ExpectedSchemaVersion
    BEGIN SET @Status=20;RETURN;END;

    IF (SELECT COUNT(*) FROM OPENJSON(@ValuesJson))>16 OR EXISTS (SELECT 1 FROM OPENJSON(@ValuesJson) WHERE [type]<>5)
    BEGIN SET @Status=21;RETURN;END;
    IF EXISTS (
        SELECT 1 FROM OPENJSON(@ValuesJson) o
        OUTER APPLY (SELECT COUNT(*) AS Total,
            SUM(CASE WHEN p.[key] COLLATE Latin1_General_100_BIN2='fieldId' AND DATALENGTH(p.[key])=14 AND p.[type]=1 THEN 1 ELSE 0 END) AS IdCount,
            SUM(CASE WHEN p.[key] COLLATE Latin1_General_100_BIN2='value' AND DATALENGTH(p.[key])=10 AND p.[type] IN (0,1,3) THEN 1 ELSE 0 END) AS ValueCount
            FROM OPENJSON(o.[value]) p) p
        WHERE p.Total<>2 OR p.IdCount<>1 OR p.ValueCount<>1)
    BEGIN SET @Status=21;RETURN;END;

    DECLARE @Raw TABLE(Ordinal INT PRIMARY KEY,FieldIdText NVARCHAR(MAX),WireType INT,WireValue NVARCHAR(MAX));
    INSERT @Raw
        SELECT CONVERT(INT,o.[key]),p.FieldIdText,p.WireType,p.WireValue
        FROM OPENJSON(@ValuesJson) o
        CROSS APPLY (SELECT MAX(CASE WHEN [key]='fieldId' THEN [value] END) AS FieldIdText,
            MAX(CASE WHEN [key]='value' THEN [type] END) AS WireType,
            MAX(CASE WHEN [key]='value' THEN [value] END) AS WireValue
            FROM OPENJSON(o.[value])) p;

    IF EXISTS (SELECT 1 FROM @Raw WHERE FieldIdText IS NULL OR DATALENGTH(FieldIdText) NOT BETWEEN 2 AND 38
        OR DATALENGTH(FieldIdText)<>2*LEN(FieldIdText) OR TRY_CONVERT(BIGINT,LEFT(FieldIdText,20)) IS NULL
        OR TRY_CONVERT(BIGINT,LEFT(FieldIdText,20))<=0
        OR FieldIdText COLLATE Latin1_General_100_BIN2<>CONVERT(VARCHAR(20),TRY_CONVERT(BIGINT,LEFT(FieldIdText,20))))
        OR EXISTS(SELECT FieldIdText COLLATE Latin1_General_100_BIN2 FROM @Raw GROUP BY FieldIdText COLLATE Latin1_General_100_BIN2 HAVING COUNT(*)>1)
    BEGIN SET @Status=21;RETURN;END;

    DECLARE @Input TABLE(FieldId BIGINT PRIMARY KEY,FieldType VARCHAR(8) COLLATE Latin1_General_100_BIN2,
        WireType INT,WireValue NVARCHAR(MAX));
    INSERT @Input
        SELECT f.FieldId,f.FieldType,r.WireType,r.WireValue
        FROM @Raw r JOIN dbo.LabRequestCustomFields f ON f.OrganizationId=@OrganizationId
            AND f.FieldId=TRY_CONVERT(BIGINT,LEFT(r.FieldIdText,20)) AND f.IsActive=1;
    DECLARE @Inserted INT=@@ROWCOUNT;
    IF @Inserted<>(SELECT COUNT(*) FROM @Raw)
    BEGIN SET @Status=21;RETURN;END;

    DECLARE @Whitespace NVARCHAR(32)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)
        +NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)
        +NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)
        +NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
    IF EXISTS(SELECT 1 FROM dbo.LabRequestCustomFields f LEFT JOIN @Input i ON i.FieldId=f.FieldId
        WHERE f.OrganizationId=@OrganizationId AND f.IsActive=1 AND f.IsRequired=1
        AND (i.FieldId IS NULL OR i.WireType=0 OR (f.FieldType='text' AND LEN(TRIM(@Whitespace FROM i.WireValue))=0)))
    BEGIN SET @Status=21;RETURN;END;

    IF EXISTS(SELECT 1 FROM @Input i WHERE i.WireType<>0 AND (
        (i.FieldType='text' AND (i.WireType<>1 OR DATALENGTH(i.WireValue)>1000))
        OR (i.FieldType='boolean' AND i.WireType<>3)
        OR (i.FieldType='date' AND (
            i.WireType<>1 OR DATALENGTH(i.WireValue)<>20 OR TRY_CONVERT(DATE,LEFT(i.WireValue,10),23) IS NULL
            OR i.WireValue COLLATE Latin1_General_100_BIN2<>CONVERT(VARCHAR(10),TRY_CONVERT(DATE,LEFT(i.WireValue,10),23),23)))
        OR (i.FieldType='enum' AND (
            i.WireType<>1 OR DATALENGTH(i.WireValue) NOT BETWEEN 2 AND 64 OR DATALENGTH(i.WireValue)<>2*LEN(i.WireValue)
            OR NOT EXISTS(SELECT 1 FROM dbo.LabRequestCustomOptions o
                WHERE o.OrganizationId=@OrganizationId AND o.FieldId=i.FieldId
                AND o.OptionCode=i.WireValue COLLATE Latin1_General_100_BIN2)))
    ))
    BEGIN SET @Status=21;RETURN;END;

    -- decimal(18,4) accepts only invariant canonical decimal strings, never
    -- scientific notation, rounding, numeric JSON, leading zeroes or whitespace.
    IF EXISTS(
        SELECT 1 FROM @Input i
        CROSS APPLY(SELECT CASE WHEN LEFT(i.WireValue,1)=N'-' THEN STUFF(i.WireValue,1,1,N'') ELSE i.WireValue END AS Magnitude) m
        CROSS APPLY(SELECT CHARINDEX(N'.',m.Magnitude) AS Dot) d
        CROSS APPLY(SELECT LEFT(m.Magnitude,CASE WHEN d.Dot=0 THEN LEN(m.Magnitude) ELSE d.Dot-1 END) AS Whole,
            CASE WHEN d.Dot>0 THEN SUBSTRING(m.Magnitude,d.Dot+1,LEN(m.Magnitude)) ELSE NULL END AS Fraction) p
        WHERE i.WireType<>0 AND i.FieldType='decimal' AND (
            i.WireType<>1 OR DATALENGTH(i.WireValue)>40 OR DATALENGTH(i.WireValue)<>2*LEN(i.WireValue)
            OR LEN(p.Whole) NOT BETWEEN 1 AND 14 OR p.Whole COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%'
            OR (LEN(p.Whole)>1 AND LEFT(p.Whole,1)=N'0')
            OR (d.Dot>0 AND (LEN(p.Fraction) NOT BETWEEN 1 AND 4 OR p.Fraction COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%'))
            OR TRY_CONVERT(DECIMAL(18,4),LEFT(i.WireValue,20)) IS NULL))
    BEGIN SET @Status=21;RETURN;END;

    -- Replace active values only. Deactivated definitions and their historical
    -- values are retained and cannot be written through this contract.
    DELETE v FROM dbo.LabRequestCustomValues v JOIN dbo.LabRequestCustomFields f
        ON f.OrganizationId=v.OrganizationId AND f.FieldId=v.FieldId AND f.IsActive=1
        WHERE v.OrganizationId=@OrganizationId AND v.RequestId=@RequestId;
    INSERT dbo.LabRequestCustomValues(OrganizationId,RequestId,FieldId,FieldType,TextValue,DecimalValue,BooleanValue,DateValue,EnumValue)
        SELECT @OrganizationId,@RequestId,FieldId,FieldType,
            CASE WHEN FieldType='text' THEN CONVERT(NVARCHAR(500),WireValue) END,
            CASE WHEN FieldType='decimal' THEN TRY_CONVERT(DECIMAL(18,4),LEFT(WireValue,20)) END,
            CASE WHEN FieldType='boolean' THEN CONVERT(BIT,CASE WHEN WireValue='true' THEN 1 ELSE 0 END) END,
            CASE WHEN FieldType='date' THEN TRY_CONVERT(DATE,LEFT(WireValue,10),23) END,
            CASE WHEN FieldType='enum' THEN CONVERT(VARCHAR(32),WireValue) END
        FROM @Input WHERE WireType<>0;
END;
