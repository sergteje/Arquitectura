-- WeatherForecast_GetAll: Get all weather forecasts with pagination
CREATE PROCEDURE dbo.WeatherForecast_GetAll
    @Page INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SELECT
        Id,
        Date,
        TemperatureC,
        Summary,
        CreatedAt,
        UpdatedAt,
        CreatedBy,
        UpdatedBy,
        Version
    FROM WeatherForecasts
    ORDER BY Id DESC
    OFFSET (CAST(@Page AS BIGINT) - 1) * @PageSize ROWS
    FETCH NEXT @PageSize ROWS ONLY;

    SELECT COUNT(1) FROM WeatherForecasts;
END
