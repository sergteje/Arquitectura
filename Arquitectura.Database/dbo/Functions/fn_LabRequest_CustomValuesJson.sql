CREATE FUNCTION dbo.fn_LabRequest_CustomValuesJson(@OrganizationId BIGINT,@RequestId BIGINT)
RETURNS NVARCHAR(MAX)
AS
BEGIN
    -- This projection is called only inside the authorized aggregate read/save
    -- transaction. It retains wire booleans and exact decimal strings.
    IF NOT EXISTS(SELECT 1 FROM dbo.LabRequestCustomFields WHERE OrganizationId=@OrganizationId AND IsActive=1)
        RETURN NULL;

    DECLARE @Version BINARY(8),@Values NVARCHAR(MAX);
    SELECT @Version=Version FROM dbo.LabRequestCustomSchemas WHERE OrganizationId=@OrganizationId;
    SELECT @Values=STRING_AGG(CONVERT(NVARCHAR(MAX),N'{"fieldId":"'+CONVERT(VARCHAR(20),v.FieldId)+N'","value":'+
        CASE WHEN v.FieldType='boolean' THEN CASE WHEN v.BooleanValue=1 THEN N'true' ELSE N'false' END
            ELSE N'"'+STRING_ESCAPE(CASE v.FieldType
                WHEN 'text' THEN v.TextValue
                WHEN 'decimal' THEN CONVERT(NVARCHAR(32),v.DecimalValue)
                WHEN 'date' THEN CONVERT(NVARCHAR(10),v.DateValue,23)
                WHEN 'enum' THEN CONVERT(NVARCHAR(32),v.EnumValue) COLLATE DATABASE_DEFAULT END,'json')+N'"'
        END+N'}') COLLATE DATABASE_DEFAULT,N',') WITHIN GROUP (ORDER BY v.FieldId)
    FROM dbo.LabRequestCustomValues v JOIN dbo.LabRequestCustomFields f
        ON f.OrganizationId=v.OrganizationId AND f.FieldId=v.FieldId AND f.IsActive=1
    WHERE v.OrganizationId=@OrganizationId AND v.RequestId=@RequestId;
    RETURN N'{"schemaVersion":"'+CONVERT(VARCHAR(16),@Version,2)+N'","values":['+COALESCE(@Values,N'')+N']}';
END;
