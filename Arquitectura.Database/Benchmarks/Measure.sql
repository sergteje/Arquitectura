SET NOCOUNT ON;
SET STATISTICS IO ON;
SET STATISTICS TIME ON;
SET STATISTICS XML ON;
PRINT 'Deep offset: page 991, 100 rows, tied sort values';
EXEC dbo.sp_WeatherForecast_GridData @Page=991, @PageSize=100,
    @SortingJson=N'[{"id":"TemperatureC","desc":false}]';
PRINT 'One-level grouping, unfiltered';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=100,
    @GroupBy=N'TemperatureC';
PRINT 'High-cardinality two-level grouping: small top-level page';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=2,
    @GroupByJson=N'["TemperatureC","Summary"]';
PRINT 'Three-level grouping, selective filter';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=1,
    @GroupByJson=N'["TemperatureC","Date","Summary"]',
    @FiltersJson=N'[{"id":"TemperatureC","operator":"equals","value":0},{"id":"Id","operator":"lessthan","value":25001}]';
PRINT 'Three-level grouping, unfiltered with high-cardinality top key';
EXEC dbo.sp_WeatherForecast_GridData @Page=1, @PageSize=2,
    @GroupByJson=N'["Summary","Date","TemperatureC"]';
SET STATISTICS XML OFF;
SET STATISTICS TIME OFF;
SET STATISTICS IO OFF;
GO
