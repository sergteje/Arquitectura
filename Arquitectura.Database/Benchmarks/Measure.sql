SET NOCOUNT ON;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;
PRINT 'Deep offset: page 191, 100 rows, tied sort values';
EXEC dbo.sp_WeatherForecast_GridData @Page=191, @PageSize=100,
    @SortingJson=N'[{"id":"TemperatureC","desc":false}]';
PRINT 'High-cardinality two-level grouping: small top-level page';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=2,
    @GroupByJson=N'["TemperatureC","Summary"]';
PRINT 'Three-level grouping, filtered';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=1,
    @GroupByJson=N'["TemperatureC","Date","Summary"]',
    @FiltersJson=N'[{"id":"TemperatureC","operator":"equals","value":0}]';
SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
GO
