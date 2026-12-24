-- =============================================
-- sp_WeatherForecast_GridData
-- Validated, server-side grid query for the WeatherForecasts grid
-- Columns are explicit; sort/filter identifiers resolve through server-side maps
-- and client values are read from the JSON parameters, never concatenated.
-- =============================================
CREATE PROCEDURE [dbo].[sp_WeatherForecast_GridData]
    @Search NVARCHAR(200) = NULL,
    @SortingJson NVARCHAR(MAX) = '[]',
    @FiltersJson NVARCHAR(MAX) = '[]',
    @GroupBy NVARCHAR(100) = NULL,
    @Page INT = 1,
    @PageSize INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    IF @Page IS NULL OR @Page < 1
        SET @Page = 1;
    IF @PageSize IS NULL OR @PageSize < 1
        SET @PageSize = 20;
    IF @PageSize > 100
        SET @PageSize = 100;

    DECLARE @Offset INT = (@Page - 1) * @PageSize;

    -- Whitelisted ordering
    DECLARE @OrderBy NVARCHAR(MAX) = NULL;
    IF @SortingJson IS NOT NULL AND ISJSON(@SortingJson) = 1
    BEGIN
        SELECT @OrderBy = STRING_AGG(
                   CAST(sorted.ColumnName + CASE WHEN sorted.IsDesc = 1 THEN N' DESC' ELSE N' ASC' END AS NVARCHAR(MAX)),
                   N', ')
               WITHIN GROUP (ORDER BY sorted.Seq)
        FROM (
            SELECT
                CAST(s.[key] AS INT) AS Seq,
                CASE LOWER(ISNULL(JSON_VALUE(s.[value], '$.id'), N''))
                    WHEN N'id' THEN N'Id'
                    WHEN N'date' THEN N'Date'
                    WHEN N'temperaturec' THEN N'TemperatureC'
                    WHEN N'summary' THEN N'Summary'
                    WHEN N'createdat' THEN N'CreatedAt'
                    WHEN N'updatedat' THEN N'UpdatedAt'
                    WHEN N'createdby' THEN N'CreatedBy'
                    WHEN N'updatedby' THEN N'UpdatedBy'
                END AS ColumnName,
                CASE WHEN LOWER(ISNULL(JSON_VALUE(s.[value], '$.desc'), N'false')) IN (N'true', N'1') THEN 1 ELSE 0 END AS IsDesc
            FROM OPENJSON(@SortingJson) AS s
        ) AS sorted
        WHERE sorted.ColumnName IS NOT NULL;
    END

    IF @OrderBy IS NULL OR @OrderBy = N''
        SET @OrderBy = N'Id ASC';

    -- Whitelisted filters (values are read from the JSON parameter inside dynamic SQL)
    DECLARE @Where NVARCHAR(MAX) = N'';
    DECLARE @Program NVARCHAR(MAX);
    DECLARE @Predicates TABLE ([Seq] INT PRIMARY KEY, [Sql] NVARCHAR(MAX) NOT NULL);
    IF ISJSON(@FiltersJson, OBJECT) = 1
    BEGIN
        SET @Program = JSON_QUERY(@FiltersJson, '$.program');
        SET @FiltersJson = JSON_QUERY(@FiltersJson, '$.filters');
        IF ISNULL(ISJSON(@Program, ARRAY), 0) <> 1
            OR ISNULL(ISJSON(@FiltersJson, ARRAY), 0) <> 1
            OR (SELECT COUNT(*) FROM OPENJSON(@FiltersJson)) NOT BETWEEN 1 AND 20
            THROW 50001, 'Invalid grid filter program.', 1;
    END

    DECLARE @fSeq INT, @fId NVARCHAR(100), @fOperator NVARCHAR(50);
    DECLARE @col NVARCHAR(50), @cond NVARCHAR(MAX), @fIdx NVARCHAR(10);
    DECLARE @vRaw NVARCHAR(MAX), @scalar NVARCHAR(MAX), @arrJson NVARCHAR(MAX);
    DECLARE @elem0 NVARCHAR(MAX), @elem1 NVARCHAR(MAX), @inSelect NVARCHAR(MAX);
    DECLARE @filterCursor CURSOR;
    SET @filterCursor = CURSOR FOR
        SELECT CAST([key] AS INT), JSON_VALUE([value], '$.id'), LOWER(JSON_VALUE([value], '$.operator'))
        FROM OPENJSON(@FiltersJson);

    IF @FiltersJson IS NOT NULL AND ISJSON(@FiltersJson) = 1
    BEGIN
        OPEN @filterCursor;
        FETCH NEXT FROM @filterCursor INTO @fSeq, @fId, @fOperator;

        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @col = CASE LOWER(ISNULL(@fId, N''))
                WHEN N'id' THEN N'Id'
                WHEN N'date' THEN N'Date'
                WHEN N'temperaturec' THEN N'TemperatureC'
                WHEN N'summary' THEN N'Summary'
                WHEN N'createdat' THEN N'CreatedAt'
                WHEN N'updatedat' THEN N'UpdatedAt'
                WHEN N'createdby' THEN N'CreatedBy'
                WHEN N'updatedby' THEN N'UpdatedBy'
            END;

            IF @col IS NOT NULL AND @fOperator IS NOT NULL
            BEGIN
                SET @fIdx = CAST(@fSeq AS NVARCHAR(10));
                SET @vRaw = N'JSON_VALUE(@FiltersJson, ''$[' + @fIdx + N'].value'')';
                SET @arrJson = N'JSON_QUERY(@FiltersJson, ''$[' + @fIdx + N'].value'')';

                SET @scalar = CASE
                    WHEN @col IN (N'Date', N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @vRaw + N')'
                    WHEN @col IN (N'Id', N'TemperatureC') THEN N'TRY_CONVERT(DECIMAL(38, 10), ' + @vRaw + N')'
                    ELSE @vRaw
                END;

                SET @elem0 = N'JSON_VALUE(' + @arrJson + N', ''$[0]'')';
                SET @elem1 = N'JSON_VALUE(' + @arrJson + N', ''$[1]'')';
                SET @elem0 = CASE
                    WHEN @col IN (N'Date', N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @elem0 + N')'
                    WHEN @col IN (N'Id', N'TemperatureC') THEN N'TRY_CONVERT(DECIMAL(38, 10), ' + @elem0 + N')'
                    ELSE @elem0
                END;
                SET @elem1 = CASE
                    WHEN @col IN (N'Date', N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @elem1 + N')'
                    WHEN @col IN (N'Id', N'TemperatureC') THEN N'TRY_CONVERT(DECIMAL(38, 10), ' + @elem1 + N')'
                    ELSE @elem1
                END;

                SET @inSelect = CASE
                    WHEN @col IN (N'Date', N'CreatedAt', N'UpdatedAt') THEN N'SELECT TRY_CONVERT(DATETIME2(7), [value]) FROM OPENJSON(' + @arrJson + N')'
                    WHEN @col IN (N'Id', N'TemperatureC') THEN N'SELECT TRY_CONVERT(DECIMAL(38, 10), [value]) FROM OPENJSON(' + @arrJson + N')'
                    ELSE N'SELECT [value] FROM OPENJSON(' + @arrJson + N')'
                END;

                SET @cond = CASE @fOperator
                    WHEN N'equals' THEN @col + N' = ' + @scalar
                    WHEN N'notequals' THEN @col + N' <> ' + @scalar
                    WHEN N'contains' THEN @col + N' LIKE (N''%'' + ' + @vRaw + N' + N''%'')'
                    WHEN N'notcontains' THEN N'(' + @col + N' IS NULL OR ' + @col + N' NOT LIKE (N''%'' + ' + @vRaw + N' + N''%''))'
                    WHEN N'startswith' THEN @col + N' LIKE (' + @vRaw + N' + N''%'')'
                    WHEN N'endswith' THEN @col + N' LIKE (N''%'' + ' + @vRaw + N')'
                    WHEN N'isempty' THEN N'(' + @col + N' IS NULL OR ' + @col + N' = N'''')'
                    WHEN N'isnotempty' THEN N'(' + @col + N' IS NOT NULL AND ' + @col + N' <> N'''')'
                    WHEN N'greaterthan' THEN @col + N' > ' + @scalar
                    WHEN N'greaterthanorequal' THEN @col + N' >= ' + @scalar
                    WHEN N'lessthan' THEN @col + N' < ' + @scalar
                    WHEN N'lessthanorequal' THEN @col + N' <= ' + @scalar
                    WHEN N'before' THEN @col + N' < ' + @scalar
                    WHEN N'after' THEN @col + N' > ' + @scalar
                    WHEN N'between' THEN N'(' + @col + N' >= ' + @elem0 + N' AND ' + @col + N' <= ' + @elem1 + N')'
                    WHEN N'in' THEN @col + N' IN (' + @inSelect + N')'
                    WHEN N'notin' THEN N'(' + @col + N' IS NULL OR ' + @col + N' NOT IN (' + @inSelect + N'))'
                    WHEN N'istrue' THEN @col + N' = CAST(1 AS BIT)'
                    WHEN N'isfalse' THEN @col + N' = CAST(0 AS BIT)'
                    WHEN N'istoday' THEN N'CAST(' + @col + N' AS DATE) = CAST(GETUTCDATE() AS DATE)'
                    WHEN N'isthismonth' THEN N'(YEAR(' + @col + N') = YEAR(GETUTCDATE()) AND MONTH(' + @col + N') = MONTH(GETUTCDATE()))'
                END;

                IF @cond IS NOT NULL
                BEGIN
                    IF @Program IS NULL
                        SET @Where = @Where + N' AND (' + @cond + N')';
                    ELSE
                        INSERT INTO @Predicates VALUES (@fSeq, N'(' + @cond + N')');
                END
            END

            FETCH NEXT FROM @filterCursor INTO @fSeq, @fId, @fOperator;
        END

        CLOSE @filterCursor;
        DEALLOCATE @filterCursor;
    END

    -- Postfix expression: nonnegative tokens select parameterized predicates; -1/-2 mean AND/OR.
    IF @Program IS NOT NULL
    BEGIN
        DECLARE @Operations TABLE ([Seq] INT PRIMARY KEY, [Token] INT NULL);
        INSERT INTO @Operations
            SELECT CONVERT(INT, [key]), CASE WHEN [type] = 2 THEN TRY_CONVERT(INT, [value]) END
            FROM OPENJSON(@Program);

        DECLARE @Length INT = @@ROWCOUNT;
        DECLARE @Step INT = 0, @Top INT = 0, @Token INT;
        DECLARE @Left NVARCHAR(MAX), @Right NVARCHAR(MAX);
        DECLARE @Stack TABLE ([Depth] INT PRIMARY KEY, [Sql] NVARCHAR(MAX) NOT NULL);
        IF @Length NOT BETWEEN 1 AND 39
            THROW 50001, 'Invalid grid filter program.', 1;

        WHILE @Step < @Length
        BEGIN
            SELECT @Token = [Token] FROM @Operations WHERE [Seq] = @Step;
            IF @Token >= 0
            BEGIN
                SET @cond = NULL;
                SELECT @cond = [Sql] FROM @Predicates WHERE [Seq] = @Token;
                IF @cond IS NULL
                    THROW 50001, 'Invalid grid filter program.', 1;

                SET @Top += 1;
                INSERT INTO @Stack VALUES (@Top, @cond);
            END
            ELSE IF @Token IN (-1, -2) AND @Top >= 2
            BEGIN
                SELECT @Right = [Sql] FROM @Stack WHERE [Depth] = @Top;
                DELETE FROM @Stack WHERE [Depth] = @Top;
                SET @Top -= 1;
                SELECT @Left = [Sql] FROM @Stack WHERE [Depth] = @Top;
                UPDATE @Stack SET [Sql] = N'(' + @Left
                    + CASE @Token WHEN -1 THEN N' AND ' ELSE N' OR ' END + @Right + N')'
                WHERE [Depth] = @Top;
            END
            ELSE
                THROW 50001, 'Invalid grid filter program.', 1;

            SET @Step += 1;
        END

        IF @Top <> 1
            THROW 50001, 'Invalid grid filter program.', 1;
        SELECT @Where = N' AND ' + [Sql] FROM @Stack WHERE [Depth] = 1;
    END

    IF @Search IS NOT NULL AND LTRIM(RTRIM(@Search)) <> N''
        SET @Where = @Where + N' AND (Summary LIKE (N''%'' + @Search + N''%''))';

    DECLARE @GroupColumn NVARCHAR(50) = NULL;
    IF @GroupBy IS NOT NULL AND LTRIM(RTRIM(@GroupBy)) <> N''
    BEGIN
        SET @GroupColumn = CASE LOWER(LTRIM(RTRIM(@GroupBy)))
            WHEN N'id' THEN N'Id'
            WHEN N'date' THEN N'Date'
            WHEN N'temperaturec' THEN N'TemperatureC'
            WHEN N'summary' THEN N'Summary'
            WHEN N'createdat' THEN N'CreatedAt'
            WHEN N'updatedat' THEN N'UpdatedAt'
            WHEN N'createdby' THEN N'CreatedBy'
            WHEN N'updatedby' THEN N'UpdatedBy'
        END;
    END

    DECLARE @Sql NVARCHAR(MAX);

    IF @GroupColumn IS NOT NULL
    BEGIN
        DECLARE @GroupExpr NVARCHAR(100) = CASE
            WHEN @GroupColumn IN (N'Date', N'CreatedAt', N'UpdatedAt') THEN N'CAST(' + @GroupColumn + N' AS DATE)'
            ELSE @GroupColumn
        END;

        DECLARE @GroupDesc BIT = 0;
        IF @SortingJson IS NOT NULL AND ISJSON(@SortingJson) = 1
        BEGIN
            SELECT TOP (1) @GroupDesc = CASE
                WHEN LOWER(ISNULL(JSON_VALUE([value], '$.id'), N'')) = LOWER(@GroupColumn)
                     AND LOWER(ISNULL(JSON_VALUE([value], '$.desc'), N'false')) IN (N'true', N'1')
                THEN 1 ELSE 0 END
            FROM OPENJSON(@SortingJson);
        END

        DECLARE @GroupSelect NVARCHAR(MAX) = N'SELECT ' + @GroupExpr + N' AS [' + @GroupColumn + N'], COUNT(*) AS [__count]'
            + CASE WHEN @GroupColumn <> N'TemperatureC'
                   THEN N', CAST(AVG(CAST(TemperatureC AS DECIMAL(18,2))) AS DECIMAL(18,2)) AS [TemperatureC]'
                   ELSE N'' END;

        SET @Sql = @GroupSelect + N'
        FROM dbo.WeatherForecasts
        WHERE 1 = 1' + @Where + N'
        GROUP BY ' + @GroupExpr + N'
        ORDER BY ' + @GroupExpr + CASE WHEN @GroupDesc = 1 THEN N' DESC' ELSE N' ASC' END + N'
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

        SELECT COUNT(*) AS TotalCount
        FROM (
            SELECT ' + @GroupExpr + N' AS [GroupKey]
            FROM dbo.WeatherForecasts
            WHERE 1 = 1' + @Where + N'
            GROUP BY ' + @GroupExpr + N'
        ) AS grouped;';
    END
    ELSE
    BEGIN
        SET @Sql = N'
        SELECT Id, Date, TemperatureC, Summary, CreatedAt, UpdatedAt, CreatedBy, UpdatedBy
        FROM dbo.WeatherForecasts
        WHERE 1 = 1' + @Where + N'
        ORDER BY ' + @OrderBy + N'
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

        SELECT COUNT(*) AS TotalCount
        FROM dbo.WeatherForecasts
        WHERE 1 = 1' + @Where + N';';
    END

    EXEC sys.sp_executesql @Sql,
        N'@Offset INT, @PageSize INT, @Search NVARCHAR(200), @FiltersJson NVARCHAR(MAX)',
        @Offset = @Offset,
        @PageSize = @PageSize,
        @Search = @Search,
        @FiltersJson = @FiltersJson;
END
GO
