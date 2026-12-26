-- Legacy neutral submitted requests predate the immutable submitter column. Before the workflow laboratory,
-- only submission could set UpdatedByUserId after draft, so this is the trusted submit actor.
-- Repeat publish is a no-op; original idempotent receipts remain immutable.
UPDATE dbo.LabRequests SET SubmittedByUserId=UpdatedByUserId
WHERE State='submitted' AND SubmittedByUserId IS NULL;
GO

-- Expand the existing scoped LabRequests definition only when new workflow options are missing.
-- Preserve unrelated metadata, existing labels/order and saved preferences. Fresh definitions
-- are seeded with all five states; a repeat publish is a no-op.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
DECLARE @WorkflowTableId INT,@WorkflowColumnId INT,@WorkflowMetadata NVARCHAR(MAX);
SELECT @WorkflowTableId=td.Id,@WorkflowColumnId=tc.Id,@WorkflowMetadata=tc.MetadataJson
FROM dbo.TableDefinitions td WITH (UPDLOCK,HOLDLOCK)
JOIN dbo.TableColumns tc WITH (UPDLOCK,HOLDLOCK) ON tc.TableId=td.Id
WHERE td.TableKey=N'LabRequests' AND tc.ColumnKey=N'State';
IF ISJSON(@WorkflowMetadata,OBJECT)=1 AND ISJSON(JSON_QUERY(@WorkflowMetadata,'$.options'),ARRAY)=1
BEGIN
    DECLARE @MissingWorkflowOptions TABLE(Ordinal INT PRIMARY KEY,Value NVARCHAR(16),Label NVARCHAR(64));
    INSERT @MissingWorkflowOptions(Ordinal,Value,Label)
        SELECT v.Ordinal,v.Value,v.Label FROM (VALUES
            (1,N'approved',N'Aprobada'),(2,N'rejected',N'Rechazada'),(3,N'executed',N'Ejecutada')) v(Ordinal,Value,Label)
        WHERE NOT EXISTS(SELECT 1 FROM OPENJSON(@WorkflowMetadata,'$.options') j
            WHERE JSON_VALUE(CASE WHEN j.[type]=5 THEN j.[value] ELSE N'{}' END,'$.value')
                COLLATE Latin1_General_100_BIN2=v.Value);
    IF EXISTS(SELECT 1 FROM @MissingWorkflowOptions)
    BEGIN
        DECLARE @OptionOrdinal INT,@OptionValue NVARCHAR(16),@OptionLabel NVARCHAR(64);
        WHILE EXISTS(SELECT 1 FROM @MissingWorkflowOptions)
        BEGIN
            SELECT TOP(1) @OptionOrdinal=Ordinal,@OptionValue=Value,@OptionLabel=Label
                FROM @MissingWorkflowOptions ORDER BY Ordinal;
            SET @WorkflowMetadata=JSON_MODIFY(@WorkflowMetadata,'append $.options',
                JSON_QUERY((SELECT @OptionValue AS [value],@OptionLabel AS label FOR JSON PATH,WITHOUT_ARRAY_WRAPPER)));
            DELETE @MissingWorkflowOptions WHERE Ordinal=@OptionOrdinal;
        END;
        UPDATE dbo.TableColumns SET MetadataJson=@WorkflowMetadata WHERE Id=@WorkflowColumnId;
        UPDATE dbo.TableDefinitions SET DefinitionVersion=DefinitionVersion+1 WHERE Id=@WorkflowTableId;
    END;
END;
COMMIT TRANSACTION;
GO
