-- WeatherForecast_Create: Create a new weather forecast
CREATE PROCEDURE dbo.WeatherForecast_Create
    @Date DATETIME,
    @TemperatureC INT,
    @Summary NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.WeatherForecasts (Date, TemperatureC, Summary)
    OUTPUT inserted.Id, inserted.Version
    VALUES (@Date, @TemperatureC, @Summary);
END