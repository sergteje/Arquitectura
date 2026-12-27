-- Discrete, bounded diagnostic only in the empty-seeded disposable k6 DB.
-- Same parameters actually sampled by the 10M scale profile (third page selector).
SET NOCOUNT ON;
IF DB_NAME()<>N'Arquitectura' OR (SELECT COUNT_BIG(*) FROM dbo.WeatherForecasts)<>10000000
    THROW 51000,'Plan diagnostic requires the exact disposable 10M fixture.',1;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;
PRINT 'K6 plan: Grid sort TemperatureC ascending + stable Id, page 1000, size 20';
EXEC dbo.sp_WeatherForecast_GridData @Page=1000,@PageSize=20,
    @SortingJson=N'[{"id":"TemperatureC","desc":false}]';
PRINT 'K6 plan: Grid filter TemperatureC=0 sorted Id, page 1000, size 20';
EXEC dbo.sp_WeatherForecast_GridData @Page=1000,@PageSize=20,
    @SortingJson=N'[{"id":"Id","desc":false}]',
    @FiltersJson=N'[{"id":"TemperatureC","operator":"equals","value":0}]';
SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
GO
