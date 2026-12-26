CREATE FUNCTION dbo.fn_LabRequest_PricingComplete(@OrganizationId BIGINT,@RequestId BIGINT)
RETURNS BIT
AS
BEGIN
    DECLARE @CurrencyCode VARCHAR(3),@LineCount INT,@PricedCount INT,@Total DECIMAL(38,0);
    SELECT @CurrencyCode=CurrencyCode FROM dbo.LabRequests WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
    SELECT @LineCount=COUNT(*),@PricedCount=COUNT(LineTotalMinor),@Total=SUM(CONVERT(DECIMAL(38,0),LineTotalMinor))
        FROM dbo.LabRequestLines WHERE OrganizationId=@OrganizationId AND RequestId=@RequestId;
    RETURN CASE WHEN @LineCount BETWEEN 1 AND 50 AND
        ((@CurrencyCode IS NULL AND @PricedCount=0)
        OR (@CurrencyCode IS NOT NULL AND @PricedCount=@LineCount AND @Total BETWEEN 0 AND 9223372036854775807))
        THEN 1 ELSE 0 END;
END;
