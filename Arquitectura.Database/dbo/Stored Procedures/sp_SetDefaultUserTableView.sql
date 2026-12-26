-- =============================================
-- sp_SetDefaultUserTableView
-- Marks a personal view as the only default for its user and table
-- Outcome: SAVED | NOT_FOUND
-- =============================================
CREATE PROCEDURE [dbo].[sp_SetDefaultUserTableView]
    @UserId INT,
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TableId INT = (
        SELECT v.TableId
        FROM dbo.UserTableViews AS v
        INNER JOIN dbo.TableDefinitions AS t ON t.Id = v.TableId
        WHERE v.OrganizationId IS NULL AND v.AccessMask=0 AND v.Id = @Id AND v.UserId = @UserId AND t.IsActive = 1
    );

    IF @TableId IS NULL
    BEGIN
        SELECT 'NOT_FOUND' AS Outcome;
        RETURN;
    END

    BEGIN TRY
        BEGIN TRANSACTION;

        UPDATE dbo.UserTableViews
        SET IsDefault = 0, UpdatedAt = GETUTCDATE()
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId AND IsDefault = 1 AND Id <> @Id;

        UPDATE dbo.UserTableViews
        SET IsDefault = 1, UpdatedAt = GETUTCDATE()
        WHERE OrganizationId IS NULL AND AccessMask=0 AND Id = @Id AND UserId = @UserId;

        COMMIT TRANSACTION;
        SELECT 'SAVED' AS Outcome;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;
        THROW;
    END CATCH
END
GO
