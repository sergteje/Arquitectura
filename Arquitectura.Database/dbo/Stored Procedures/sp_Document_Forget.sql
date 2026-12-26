CREATE PROCEDURE dbo.sp_Document_Forget
    @StorageScope UNIQUEIDENTIFIER, @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    DELETE dbo.PrivateDocuments WHERE Id=@Id AND StorageScope=@StorageScope AND State=2;
    SELECT CAST(1 AS BIT);
END;
