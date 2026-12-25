-- WeatherForecast_Delete: Delete a weather forecast by ID
CREATE PROCEDURE dbo.WeatherForecast_Delete
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM WeatherForecasts
    WHERE Id = @Id;

    SELECT @@ROWCOUNT;
END
