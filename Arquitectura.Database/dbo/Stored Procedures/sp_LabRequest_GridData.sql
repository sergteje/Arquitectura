-- Laboratory requests scoped grid. Filter/sort/group program follows the existing Weather grid;
-- this provider has its own fixed SQL source/column map and typed expected statuses.
CREATE PROCEDURE [dbo].[sp_LabRequest_GridData]
    @OrganizationId BIGINT,
    @ActorUserId INT,
    @RequiredAccessMask TINYINT,
    @Search NVARCHAR(MAX) = NULL,
    @SortingJson NVARCHAR(MAX) = '[]',
    @FiltersJson NVARCHAR(MAX) = '[]',
    @GroupByJson NVARCHAR(MAX) = NULL,
    @AggregatesJson NVARCHAR(MAX) = NULL,
    @Page INT = 1,
    @PageSize INT = 20,
    @GroupPathJson NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Active BIT,@CurrentMask TINYINT=0;
        SELECT @Active=IsActive FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id=@OrganizationId;
        IF @Active IS NULL OR @Active=0 OR NOT EXISTS(
            SELECT 1 FROM dbo.OrganizationMemberships m JOIN dbo.Users u ON u.Id=m.UserId
            WHERE m.OrganizationId=@OrganizationId AND m.UserId=@ActorUserId AND m.IsActive=1 AND u.IsActive=1)
        BEGIN COMMIT TRANSACTION; SELECT 1 AS Status; RETURN; END;
        SELECT @CurrentMask=AccessMask FROM dbo.fn_LabRequestReadMask(@OrganizationId,@ActorUserId);
        IF @RequiredAccessMask NOT IN (1,2,5,6) OR @RequiredAccessMask IS NULL OR @CurrentMask=0
            OR ((@RequiredAccessMask & 2)=2 AND (@CurrentMask & 2)<>2)
            OR ((@RequiredAccessMask & 4)=4 AND (@CurrentMask & 4)<>4)
        BEGIN COMMIT TRANSACTION; SELECT 2 AS Status; RETURN; END;

        -- The requested (or persisted export) access is a ceiling; newly gained grants cannot widen it.
        -- The single fixed server-owned projection is used for every count, filter, search and group.
        DECLARE @NotesAllowed BIT=CASE WHEN (@RequiredAccessMask & 4)=4 THEN 1 ELSE 0 END;
        DECLARE @ReadAll BIT=CASE WHEN (@RequiredAccessMask & 2)=2 THEN 1 ELSE 0 END;
        DECLARE @InternalColumns NVARCHAR(200)=N'Id, Subject, State, CreatedAt, UpdatedAt, LineCount'
            + CASE WHEN @NotesAllowed=1 THEN N', Notes' ELSE N'' END;
        DECLARE @SourceSql NVARCHAR(MAX)=N'(SELECT r.RequestId AS Id, r.Subject, r.State,
            r.CreatedAtUtc AS CreatedAt, r.UpdatedAtUtc AS UpdatedAt,
            (SELECT COUNT(*) FROM dbo.LabRequestLines l WHERE l.OrganizationId=r.OrganizationId AND l.RequestId=r.RequestId) AS LineCount'
            + CASE WHEN @NotesAllowed=1 THEN N', r.Notes' ELSE N'' END
            + N' FROM dbo.LabRequests r WHERE r.OrganizationId=@OrganizationId
                AND (@ReadAll=1 OR r.CreatedByUserId=@ActorUserId)) AS authorized';


    IF @Page IS NULL OR @Page<1 OR @PageSize IS NULL OR @PageSize NOT BETWEEN 1 AND 100
        OR DATALENGTH(@Search)>400 OR DATALENGTH(@SortingJson)>8192 OR DATALENGTH(@FiltersJson)>131072
        OR DATALENGTH(@GroupByJson)>8192 OR DATALENGTH(@GroupPathJson)>8192 OR DATALENGTH(@AggregatesJson)>8192
        OR ISNULL(ISJSON(@SortingJson,ARRAY),0)<>1
        OR (SELECT COUNT(*) FROM OPENJSON(CASE WHEN ISJSON(@SortingJson,ARRAY)=1 THEN @SortingJson ELSE N'[]' END))>5
        OR (ISNULL(ISJSON(@FiltersJson,ARRAY),0)<>1 AND ISNULL(ISJSON(@FiltersJson,OBJECT),0)<>1)
        OR (@GroupByJson IS NOT NULL AND ISNULL(ISJSON(@GroupByJson,ARRAY),0)<>1)
        OR (@AggregatesJson IS NOT NULL AND ISNULL(ISJSON(@AggregatesJson,ARRAY),0)<>1)
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

    DECLARE @Offset BIGINT = (CONVERT(BIGINT, @Page) - 1) * @PageSize;

    IF EXISTS(SELECT 1 FROM OPENJSON(@SortingJson) WHERE [type]<>5)
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
    IF EXISTS(
        SELECT LOWER(JSON_VALUE([value],'$.id')) FROM OPENJSON(@SortingJson)
        GROUP BY LOWER(JSON_VALUE([value],'$.id')) HAVING COUNT(*)>1)
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
    IF @GroupPathJson IS NOT NULL AND @GroupByJson IS NOT NULL AND @GroupByJson<>N'[]'
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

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
                    WHEN N'subject' THEN N'Subject'
                    WHEN N'state' THEN N'State'
                    WHEN N'createdat' THEN N'CreatedAt'
                    WHEN N'updatedat' THEN N'UpdatedAt'
                    WHEN N'linecount' THEN N'LineCount'
                    WHEN N'notes' THEN CASE WHEN @NotesAllowed=1 THEN N'Notes' END
                END AS ColumnName,
                CASE WHEN LOWER(ISNULL(JSON_VALUE(s.[value], '$.desc'), N'false')) IN (N'true', N'1') THEN 1 ELSE 0 END AS IsDesc
            FROM OPENJSON(@SortingJson) AS s
        ) AS sorted
        WHERE sorted.ColumnName IS NOT NULL;
    END

    IF EXISTS(
        SELECT 1 FROM OPENJSON(@SortingJson) j
        WHERE j.[type]<>5 OR LOWER(ISNULL(JSON_VALUE(j.[value],'$.id'),N'')) NOT IN
            (N'id',N'subject',N'state',N'createdat',N'updatedat',N'linecount',CASE WHEN @NotesAllowed=1 THEN N'notes' ELSE N'' END)
            OR ISNULL(JSON_VALUE(j.[value],'$.id'),N'')=N'')
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
    IF @OrderBy IS NULL OR @OrderBy = N''
        SET @OrderBy = N'Id ASC';
    ELSE IF CHARINDEX(N', Id ', N', ' + @OrderBy) = 0
        SET @OrderBy = @OrderBy + N', Id ASC';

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
            OR (SELECT COUNT(*) FROM OPENJSON(CASE WHEN ISJSON(@FiltersJson,ARRAY)=1 THEN @FiltersJson ELSE N'[]' END)) NOT BETWEEN 1 AND 20
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
    END

    IF ISNULL(ISJSON(@FiltersJson,ARRAY),0)<>1 OR (SELECT COUNT(*) FROM OPENJSON(CASE WHEN ISJSON(@FiltersJson,ARRAY)=1 THEN @FiltersJson ELSE N'[]' END))>20
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
    IF EXISTS(SELECT 1 FROM OPENJSON(@FiltersJson) WHERE [type]<>5)
    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

    DECLARE @fSeq INT, @fId NVARCHAR(100), @fOperator NVARCHAR(50);
    DECLARE @col NVARCHAR(50), @cond NVARCHAR(MAX), @fIdx NVARCHAR(10);
    DECLARE @vRaw NVARCHAR(MAX), @scalar NVARCHAR(MAX), @arrJson NVARCHAR(MAX);
    DECLARE @like NVARCHAR(MAX);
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
                    WHEN N'subject' THEN N'Subject'
                    WHEN N'state' THEN N'State'
                    WHEN N'createdat' THEN N'CreatedAt'
                    WHEN N'updatedat' THEN N'UpdatedAt'
                    WHEN N'linecount' THEN N'LineCount'
                    WHEN N'notes' THEN CASE WHEN @NotesAllowed=1 THEN N'Notes' END
            END;

            IF @col IS NULL OR @fOperator IS NULL OR
                (@col=N'Id' AND @fOperator NOT IN (N'equals',N'in')) OR
                (@col IN (N'Subject',N'Notes') AND @fOperator NOT IN (N'equals',N'notequals',N'contains',N'notcontains',N'startswith',N'endswith',N'isempty',N'isnotempty')) OR
                (@col=N'State' AND @fOperator NOT IN (N'equals',N'notequals',N'in',N'notin')) OR
                (@col IN (N'CreatedAt',N'UpdatedAt') AND @fOperator NOT IN (N'equals',N'before',N'after',N'between',N'istoday',N'isthismonth')) OR
                (@col=N'LineCount' AND @fOperator NOT IN (N'equals',N'notequals',N'greaterthan',N'greaterthanorequal',N'lessthan',N'lessthanorequal',N'between'))
                BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
            IF @col=N'Id'
            BEGIN
                DECLARE @IdentityValue NVARCHAR(MAX)=JSON_VALUE(@FiltersJson,N'$['+CONVERT(NVARCHAR(10),@fSeq)+N'].value');
                DECLARE @IdentityArray NVARCHAR(MAX)=JSON_QUERY(@FiltersJson,N'$['+CONVERT(NVARCHAR(10),@fSeq)+N'].value');
                IF @fOperator=N'equals' AND (NOT EXISTS(
                    SELECT 1 FROM OPENJSON(JSON_QUERY(@FiltersJson,N'$['+CONVERT(NVARCHAR(10),@fSeq)+N']')) f WHERE f.[key]='value' AND f.[type]=1)
                    OR @IdentityValue IS NULL OR TRY_CONVERT(BIGINT,@IdentityValue) IS NULL
                    OR TRY_CONVERT(BIGINT,@IdentityValue)<=0 OR CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,@IdentityValue))<>@IdentityValue
                    OR DATALENGTH(CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,@IdentityValue)))<>DATALENGTH(@IdentityValue))
                    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
                IF @fOperator=N'in'
                BEGIN
                    IF ISNULL(ISJSON(@IdentityArray,ARRAY),0)<>1
                        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
                    IF (SELECT COUNT(*) FROM OPENJSON(@IdentityArray)) NOT BETWEEN 1 AND 100
                        OR EXISTS(SELECT 1 FROM OPENJSON(@IdentityArray) WHERE [type]<>1 OR TRY_CONVERT(BIGINT,[value]) IS NULL
                            OR TRY_CONVERT(BIGINT,[value])<=0 OR CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,[value]))<>[value]
                            OR DATALENGTH(CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,[value])))<>DATALENGTH([value]))
                        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
                END;
            END;
            IF @col IS NOT NULL AND @fOperator IS NOT NULL
            BEGIN
                SET @fIdx = CAST(@fSeq AS NVARCHAR(10));
                SET @vRaw = N'JSON_VALUE(@FiltersJson, ''$[' + @fIdx + N'].value'')';
                -- Escape SQL LIKE metacharacters; user search/filter text is literal.
                SET @like = N'REPLACE(REPLACE(REPLACE(' + @vRaw
                    + N', N''['', N''[[]''), N''%'', N''[%]''), N''_'', N''[_]'')';
                SET @arrJson = N'JSON_QUERY(@FiltersJson, ''$[' + @fIdx + N'].value'')';

                SET @scalar = CASE
                    WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @vRaw + N')'
                    WHEN @col IN (N'Id', N'LineCount') THEN N'TRY_CONVERT(BIGINT, ' + @vRaw + N')'
                    ELSE @vRaw
                END;

                SET @elem0 = N'JSON_VALUE(' + @arrJson + N', ''$[0]'')';
                SET @elem1 = N'JSON_VALUE(' + @arrJson + N', ''$[1]'')';
                SET @elem0 = CASE
                    WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @elem0 + N')'
                    WHEN @col IN (N'Id', N'LineCount') THEN N'TRY_CONVERT(BIGINT, ' + @elem0 + N')'
                    ELSE @elem0
                END;
                SET @elem1 = CASE
                    WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATETIME2(7), ' + @elem1 + N')'
                    WHEN @col IN (N'Id', N'LineCount') THEN N'TRY_CONVERT(BIGINT, ' + @elem1 + N')'
                    ELSE @elem1
                END;

                SET @inSelect = CASE
                    WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'SELECT TRY_CONVERT(DATETIME2(7), [value]) FROM OPENJSON(' + @arrJson + N')'
                    WHEN @col IN (N'Id', N'LineCount') THEN N'SELECT TRY_CONVERT(BIGINT, [value]) FROM OPENJSON(' + @arrJson + N')'
                    ELSE N'SELECT [value] FROM OPENJSON(' + @arrJson + N')'
                END;

                SET @cond = CASE @fOperator
                    WHEN N'equals' THEN @col + N' = ' + @scalar
                    WHEN N'notequals' THEN @col + N' <> ' + @scalar
                    WHEN N'contains' THEN @col + N' LIKE (N''%'' + ' + @like + N' + N''%'')'
                    WHEN N'notcontains' THEN N'(' + @col + N' IS NULL OR ' + @col + N' NOT LIKE (N''%'' + ' + @like + N' + N''%''))'
                    WHEN N'startswith' THEN @col + N' LIKE (' + @like + N' + N''%'')'
                    WHEN N'endswith' THEN @col + N' LIKE (N''%'' + ' + @like + N')'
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
        IF @Length NOT BETWEEN 1 AND 39 OR EXISTS(
            SELECT 1 FROM @Predicates p WHERE (SELECT COUNT(*) FROM @Operations o WHERE o.[Token]=p.[Seq])<>1)
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

        WHILE @Step < @Length
        BEGIN
            SELECT @Token = [Token] FROM @Operations WHERE [Seq] = @Step;
            IF @Token >= 0
            BEGIN
                SET @cond = NULL;
                SELECT @cond = [Sql] FROM @Predicates WHERE [Seq] = @Token;
                IF @cond IS NULL
                    BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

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
                BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

            SET @Step += 1;
        END

        IF @Top <> 1
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        SELECT @Where = N' AND ' + [Sql] FROM @Stack WHERE [Depth] = 1;
    END

    IF @Search IS NOT NULL AND LTRIM(RTRIM(@Search)) <> N''
    BEGIN
        DECLARE @SearchLiteral NVARCHAR(MAX)=N'(N''%'' + REPLACE(REPLACE(REPLACE(@Search, N''['', N''[[]''), N''%'', N''[%]''), N''_'', N''[_]'') + N''%'')';
        SET @Where += N' AND (Subject LIKE '+@SearchLiteral
            + CASE WHEN @NotesAllowed=1 THEN N' OR Notes LIKE '+@SearchLiteral ELSE N'' END + N')';
    END;

    -- A drill-down uses the exact grouping expressions, not the public filter operators.
    -- Group keys are independently bounded to three and still use whitelisted identifiers.
    IF @GroupPathJson IS NOT NULL
    BEGIN
        IF ISNULL(ISJSON(@GroupPathJson, ARRAY), 0) <> 1
            OR (SELECT COUNT(*) FROM OPENJSON(CASE WHEN ISJSON(@GroupPathJson, ARRAY)=1 THEN @GroupPathJson ELSE N'[]' END)) NOT BETWEEN 1 AND 3
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

        IF EXISTS(SELECT 1 FROM OPENJSON(@GroupPathJson) WHERE [type]<>5)
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        IF EXISTS(SELECT LOWER(JSON_VALUE([value],'$.id')) FROM OPENJSON(@GroupPathJson)
            GROUP BY LOWER(JSON_VALUE([value],'$.id')) HAVING COUNT(*)>1)
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        IF EXISTS(SELECT 1 FROM OPENJSON(@GroupPathJson) r
            WHERE (SELECT COUNT(*) FROM OPENJSON(r.[value]) f WHERE f.[key]='value' AND f.[type] IN (0,1,2,3))<>1)
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

        -- Canonical identity is part of the SQL boundary too, not just the API validator.
        IF EXISTS(SELECT 1 FROM OPENJSON(@GroupPathJson) r
            CROSS APPLY OPENJSON(r.[value]) f
            WHERE LOWER(JSON_VALUE(r.[value],'$.id'))=N'id' AND f.[key]='value'
                AND (f.[type]<>1 OR TRY_CONVERT(BIGINT,f.[value]) IS NULL OR TRY_CONVERT(BIGINT,f.[value])<=0
                    OR CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,f.[value]))<>f.[value]
                    OR DATALENGTH(CONVERT(NVARCHAR(20),TRY_CONVERT(BIGINT,f.[value])))<>DATALENGTH(f.[value])))
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

        DECLARE @pathCursor CURSOR;
        SET @pathCursor = CURSOR FAST_FORWARD FOR
            SELECT CONVERT(INT, [key]), JSON_VALUE([value], '$.id')
            FROM OPENJSON(@GroupPathJson);

        OPEN @pathCursor;
        FETCH NEXT FROM @pathCursor INTO @fSeq, @fId;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            SET @col = CASE LOWER(ISNULL(@fId, N''))
                WHEN N'id' THEN N'Id'
                    WHEN N'subject' THEN N'Subject'
                    WHEN N'state' THEN N'State'
                    WHEN N'createdat' THEN N'CreatedAt'
                    WHEN N'updatedat' THEN N'UpdatedAt'
                    WHEN N'linecount' THEN N'LineCount'
                    WHEN N'notes' THEN CASE WHEN @NotesAllowed=1 THEN N'Notes' END
            END;
            IF @col IS NULL
                BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

            SET @fIdx = CAST(@fSeq AS NVARCHAR(10));
            SET @vRaw = N'JSON_VALUE(@GroupPathJson, ''$[' + @fIdx + N'].value'')';
            SET @scalar = CASE
                WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'TRY_CONVERT(DATE, ' + @vRaw + N')'
                WHEN @col IN (N'Id', N'LineCount') THEN N'TRY_CONVERT(BIGINT, ' + @vRaw + N')'
                ELSE @vRaw
            END;
            DECLARE @PathExpr NVARCHAR(100) = CASE
                WHEN @col IN (N'CreatedAt', N'UpdatedAt') THEN N'CAST(' + @col + N' AS DATE)'
                ELSE @col
            END;

            -- NULL and the empty string are distinct grouped keys.
            SET @Where += N' AND (' + @PathExpr + N' = ' + @scalar
                + N' OR (' + @PathExpr + N' IS NULL AND ' + @vRaw + N' IS NULL))';

            FETCH NEXT FROM @pathCursor INTO @fSeq, @fId;
        END;
        CLOSE @pathCursor;
        DEALLOCATE @pathCursor;
    END;


    DECLARE @GroupCols TABLE (
        Seq INT PRIMARY KEY,
        ColumnName NVARCHAR(50) NOT NULL,
        Expr NVARCHAR(100) NOT NULL
    );
    IF @GroupByJson IS NOT NULL AND ISJSON(@GroupByJson) = 1 AND LEFT(LTRIM(@GroupByJson), 1) = N'['
    BEGIN
        DECLARE @RequestedGroups INT = (SELECT COUNT(*) FROM OPENJSON(@GroupByJson));
        IF @RequestedGroups > 0
        BEGIN
            INSERT INTO @GroupCols (Seq, ColumnName, Expr)
            SELECT CAST(j.[key] AS INT),
                   mapped.ColumnName,
                   CASE
                       WHEN mapped.ColumnName IN (N'CreatedAt', N'UpdatedAt')
                           THEN N'CAST(' + mapped.ColumnName + N' AS DATE)'
                       ELSE mapped.ColumnName
                   END
            FROM OPENJSON(@GroupByJson) AS j
            CROSS APPLY (
                SELECT CASE LOWER(ISNULL(j.[value], N''))
                    WHEN N'id' THEN N'Id'
                    WHEN N'subject' THEN N'Subject'
                    WHEN N'state' THEN N'State'
                    WHEN N'createdat' THEN N'CreatedAt'
                    WHEN N'updatedat' THEN N'UpdatedAt'
                    WHEN N'linecount' THEN N'LineCount'
                    WHEN N'notes' THEN CASE WHEN @NotesAllowed=1 THEN N'Notes' END
                END AS ColumnName
            ) AS mapped
            WHERE mapped.ColumnName IS NOT NULL;

            IF (SELECT COUNT(*) FROM @GroupCols) <> @RequestedGroups OR @RequestedGroups > 3 OR (SELECT COUNT(DISTINCT ColumnName) FROM @GroupCols)<>@RequestedGroups
                BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        END
    END

    IF EXISTS(SELECT 1 FROM @GroupCols) AND EXISTS(
        SELECT 1 FROM OPENJSON(@SortingJson) s
        WHERE NOT EXISTS(SELECT 1 FROM @GroupCols g WHERE LOWER(g.ColumnName)=LOWER(JSON_VALUE(s.[value],'$.id'))))
        BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;

    DECLARE @Aggregates TABLE (
        Seq INT PRIMARY KEY,
        ColumnName NVARCHAR(50) NOT NULL,
        Expr NVARCHAR(200) NOT NULL
    );
    IF @AggregatesJson IS NOT NULL
    BEGIN
        IF (SELECT COUNT(*) FROM OPENJSON(@AggregatesJson))>1 OR EXISTS(SELECT 1 FROM OPENJSON(@AggregatesJson) WHERE [type]<>5)
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        IF EXISTS(
            SELECT 1 FROM OPENJSON(@AggregatesJson) j WHERE LOWER(ISNULL(JSON_VALUE(j.[value],'$.column'),N''))<>N'linecount'
            OR LOWER(ISNULL(JSON_VALUE(j.[value],'$.function'),N'')) NOT IN (N'avg',N'sum',N'min',N'max'))
            BEGIN COMMIT TRANSACTION; SELECT 3 AS Status; RETURN; END;
        INSERT @Aggregates (Seq,ColumnName,Expr)
        SELECT CONVERT(INT,[key]),N'LineCount',
            CASE LOWER(JSON_VALUE([value],'$.function'))
                WHEN N'avg' THEN N'CAST(AVG(CAST(LineCount AS DECIMAL(18,2))) AS DECIMAL(18,2))'
                WHEN N'sum' THEN N'CAST(SUM(CAST(LineCount AS DECIMAL(18,2))) AS DECIMAL(18,2))'
                WHEN N'min' THEN N'CAST(MIN(LineCount) AS DECIMAL(18,2))'
                WHEN N'max' THEN N'CAST(MAX(LineCount) AS DECIMAL(18,2))'
            END
        FROM OPENJSON(@AggregatesJson);
    END;

    DECLARE @GroupColumn NVARCHAR(50)=NULL;
    IF (SELECT COUNT(*) FROM @GroupCols)=1 SELECT @GroupColumn=ColumnName FROM @GroupCols WHERE Seq=0;

    DECLARE @GroupCount INT = (SELECT COUNT(*) FROM @GroupCols);
    DECLARE @Sql NVARCHAR(MAX);

    IF @GroupCount > 1
    BEGIN
        DECLARE @SortEntries TABLE (Id NVARCHAR(100), IsDesc BIT);
        IF @SortingJson IS NOT NULL AND ISJSON(@SortingJson) = 1
        BEGIN
            INSERT INTO @SortEntries (Id, IsDesc)
            SELECT LOWER(ISNULL(JSON_VALUE([value], '$.id'), N'')),
                   CASE WHEN LOWER(ISNULL(JSON_VALUE([value], '$.desc'), N'false')) IN (N'true', N'1') THEN 1 ELSE 0 END
            FROM OPENJSON(@SortingJson);
        END

        DECLARE @GroupOrder TABLE (Seq INT PRIMARY KEY, ColumnName NVARCHAR(50), Direction NVARCHAR(4));
        INSERT INTO @GroupOrder (Seq, ColumnName, Direction)
        SELECT c.Seq, c.ColumnName,
               CASE WHEN EXISTS (SELECT 1 FROM @SortEntries s WHERE s.Id = LOWER(c.ColumnName) AND s.IsDesc = 1)
                    THEN N'DESC' ELSE N'ASC' END
        FROM @GroupCols AS c;

        DECLARE @OrderSql NVARCHAR(MAX) = N'';
        SELECT @OrderSql = STRING_AGG(
            CAST(N'CASE WHEN [' + c.ColumnName + N'] IS NULL THEN 0 ELSE 1 END, [' + c.ColumnName + N'] '
                 + c.Direction AS NVARCHAR(MAX)),
            N', ')
            WITHIN GROUP (ORDER BY c.Seq)
        FROM @GroupOrder AS c;

        DECLARE @TopOrderSql NVARCHAR(MAX);
        SELECT @TopOrderSql = CAST(N'CASE WHEN [' + c.ColumnName + N'] IS NULL THEN 0 ELSE 1 END, ['
                 + c.ColumnName + N'] ' + c.Direction AS NVARCHAR(MAX))
        FROM @GroupOrder AS c
        WHERE c.Seq = 0;

        DECLARE @FirstColumn NVARCHAR(50) = (SELECT ColumnName FROM @GroupCols WHERE Seq = 0);
        DECLARE @FirstExpr NVARCHAR(100) = (SELECT Expr FROM @GroupCols WHERE Seq = 0);
        DECLARE @SelectedTopPredicate NVARCHAR(MAX) = N' AND EXISTS (SELECT 1 FROM #TopGroups AS t WHERE ('
            + @FirstExpr + N' = t.[TopKey] OR (' + @FirstExpr + N' IS NULL AND t.[TopKey] IS NULL)))';
        DECLARE @MultiAggregates NVARCHAR(MAX);
        SELECT @MultiAggregates = STRING_AGG(
            CAST(N', ' + a.Expr + N' AS [' + a.ColumnName + N']' AS NVARCHAR(MAX)), N'')
            WITHIN GROUP (ORDER BY a.Seq)
        FROM @Aggregates AS a
        WHERE NOT EXISTS (SELECT 1 FROM @GroupCols AS g WHERE g.ColumnName = a.ColumnName);
        SET @MultiAggregates = ISNULL(@MultiAggregates, N'');
        DECLARE @UnionSql NVARCHAR(MAX) = N'';
        DECLARE @Level INT = 0;
        DECLARE @MaxLevel INT = @GroupCount - 1;
        DECLARE @SelectCols NVARCHAR(MAX), @GroupExprs NVARCHAR(MAX), @Aggregate NVARCHAR(MAX);
        WHILE @Level <= @MaxLevel
        BEGIN
            SET @SelectCols = N'';
            SET @GroupExprs = N'';
            SELECT @SelectCols = STRING_AGG(
                CAST(CASE WHEN c.Seq <= @Level
                          THEN c.Expr + N' AS [' + c.ColumnName + N']'
                          ELSE N'NULL AS [' + c.ColumnName + N']' END AS NVARCHAR(MAX)),
                N', ') WITHIN GROUP (ORDER BY c.Seq)
            FROM @GroupCols AS c;
            SELECT @GroupExprs = STRING_AGG(CAST(c.Expr AS NVARCHAR(MAX)), N', ') WITHIN GROUP (ORDER BY c.Seq)
            FROM @GroupCols AS c
            WHERE c.Seq <= @Level;

            SET @Aggregate = @MultiAggregates;
            SET @UnionSql += CASE WHEN @Level = 0 THEN N'' ELSE N' UNION ALL ' END
                + N'SELECT ' + @SelectCols + N', COUNT_BIG(*) AS [__count]' + @Aggregate
                + N', CAST(' + CAST(@Level AS NVARCHAR(10)) + N' AS INT) AS [__level]'
                + N' FROM #SelectedRows GROUP BY ' + @GroupExprs;
            SET @Level += 1;
        END

        -- Materialize just the requested top page and a bounded input for its descendants.
        -- The total count still needs all distinct top keys; do not retain them in tempdb.
        SET @Sql = N'SELECT [' + @FirstColumn + N'] AS [TopKey], COUNT_BIG(*) OVER () AS [TotalCount]'
            + N' INTO #TopGroups FROM (SELECT DISTINCT ' + @FirstExpr + N' AS [' + @FirstColumn
            + N'] FROM ' + @SourceSql + N' WHERE 1 = 1' + @Where + N') AS topGroups'
            + N' ORDER BY ' + @TopOrderSql + N' OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;'
            + N' DECLARE @TotalCount BIGINT = (SELECT MAX([TotalCount]) FROM #TopGroups);'
            + N' IF @TotalCount IS NULL SELECT @TotalCount = COUNT_BIG(*) FROM (SELECT DISTINCT '
            + @FirstExpr + N' AS [TopKey] FROM ' + @SourceSql + N' WHERE 1 = 1' + @Where + N') AS allTopGroups;'
            + N' SELECT TOP (100001) ' + @InternalColumns
            + N' INTO #SelectedRows FROM ' + @SourceSql + N' WHERE 1 = 1' + @Where + @SelectedTopPredicate + N';'
            + N' IF (SELECT COUNT(*) FROM #SelectedRows) > 100000 BEGIN SELECT 4 AS Status; RETURN; END;'
            + N' SELECT TOP (10001) * INTO #Groups FROM (' + @UnionSql + N') AS levels;'
            + N' IF (SELECT COUNT(*) FROM #Groups) > 10000 BEGIN SELECT 4 AS Status; RETURN; END;'
            + N' SELECT 0 AS Status; SELECT * FROM #Groups ORDER BY ' + @OrderSql + N', [__level] ASC;'
            + N' SELECT @TotalCount AS TotalCount;';
    END
    ELSE IF @GroupColumn IS NOT NULL
    BEGIN
        DECLARE @GroupExpr NVARCHAR(100) = CASE
            WHEN @GroupColumn IN (N'CreatedAt', N'UpdatedAt') THEN N'CAST(' + @GroupColumn + N' AS DATE)'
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

        DECLARE @GroupAggregates NVARCHAR(MAX);
        SELECT @GroupAggregates = STRING_AGG(
            CAST(N', ' + a.Expr + N' AS [' + a.ColumnName + N']' AS NVARCHAR(MAX)), N'')
            WITHIN GROUP (ORDER BY a.Seq)
        FROM @Aggregates AS a
        WHERE a.ColumnName <> @GroupColumn;
        SET @GroupAggregates = ISNULL(@GroupAggregates, N'');

        DECLARE @GroupSelect NVARCHAR(MAX) = N'SELECT ' + @GroupExpr + N' AS [' + @GroupColumn
            + N'], COUNT_BIG(*) AS [__count]' + @GroupAggregates;

        SET @Sql = N'SELECT 0 AS Status; ' + @GroupSelect + N'
        FROM ' + @SourceSql + N'
        WHERE 1 = 1' + @Where + N'
        GROUP BY ' + @GroupExpr + N'
        ORDER BY ' + @GroupExpr + CASE WHEN @GroupDesc = 1 THEN N' DESC' ELSE N' ASC' END + N'
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

        SELECT COUNT_BIG(*) AS TotalCount
        FROM (
            SELECT ' + @GroupExpr + N' AS [GroupKey]
            FROM ' + @SourceSql + N'
            WHERE 1 = 1' + @Where + N'
            GROUP BY ' + @GroupExpr + N'
        ) AS grouped;';
    END
    ELSE
    BEGIN
        SET @Sql = N'SELECT 0 AS Status;
        SELECT ' + @InternalColumns + N'
        FROM ' + @SourceSql + N'
        WHERE 1 = 1' + @Where + N'
        ORDER BY ' + @OrderBy + N'
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

        SELECT COUNT_BIG(*) AS TotalCount
        FROM ' + @SourceSql + N'
        WHERE 1 = 1' + @Where + N';';
    END

    EXEC sys.sp_executesql @Sql,
        N'@Offset BIGINT, @PageSize INT, @Search NVARCHAR(MAX), @FiltersJson NVARCHAR(MAX), @GroupPathJson NVARCHAR(MAX), @OrganizationId BIGINT, @ActorUserId INT, @ReadAll BIT',
        @Offset = @Offset,
        @PageSize = @PageSize,
        @Search = @Search,
        @FiltersJson = @FiltersJson,
        @GroupPathJson = @GroupPathJson,
        @OrganizationId=@OrganizationId, @ActorUserId=@ActorUserId, @ReadAll=@ReadAll;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END
GO
