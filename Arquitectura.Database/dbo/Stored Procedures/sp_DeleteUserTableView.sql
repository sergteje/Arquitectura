-- =============================================
-- sp_DeleteUserTableView
-- Deletes a personal view owned by the user
-- =============================================
CREATE PROCEDURE [dbo].[sp_DeleteUserTableView]
    @UserId INT,
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.UserTableViews
    WHERE Id = @Id AND UserId = @UserId;

    SELECT @@ROWCOUNT AS DeletedRows;
END
GO
