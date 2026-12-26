CREATE FUNCTION dbo.fn_LabRequest_RequiredCustomValuesComplete(@OrganizationId BIGINT,@RequestId BIGINT)
RETURNS BIT
AS
BEGIN
    DECLARE @Whitespace NVARCHAR(32)=NCHAR(9)+NCHAR(10)+NCHAR(11)+NCHAR(12)+NCHAR(13)+NCHAR(32)
        +NCHAR(133)+NCHAR(160)+NCHAR(5760)+NCHAR(8192)+NCHAR(8193)+NCHAR(8194)+NCHAR(8195)
        +NCHAR(8196)+NCHAR(8197)+NCHAR(8198)+NCHAR(8199)+NCHAR(8200)+NCHAR(8201)+NCHAR(8202)
        +NCHAR(8232)+NCHAR(8233)+NCHAR(8239)+NCHAR(8287)+NCHAR(12288);
    IF EXISTS(SELECT 1 FROM dbo.LabRequestCustomFields f
        LEFT JOIN dbo.LabRequestCustomValues v ON v.OrganizationId=f.OrganizationId
            AND v.FieldId=f.FieldId AND v.RequestId=@RequestId
        WHERE f.OrganizationId=@OrganizationId AND f.IsActive=1 AND f.IsRequired=1
          AND (v.FieldId IS NULL OR (f.FieldType='text' AND LEN(TRIM(@Whitespace FROM v.TextValue))=0)))
        RETURN 0;
    RETURN 1;
END;
