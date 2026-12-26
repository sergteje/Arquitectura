CREATE PROCEDURE dbo.sp_Document_Exists
    @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    -- Orphan cleanup must not remove any file whose opaque ID is tracked in another root.
    SELECT CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.PrivateDocuments WHERE Id=@Id) THEN 1 ELSE 0 END AS BIT);
END;
