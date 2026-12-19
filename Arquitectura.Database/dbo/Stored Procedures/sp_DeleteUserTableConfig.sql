-- =============================================
-- sp_DeleteUserTableConfig
-- Deletes a user's table preferences and records the change in the audit history
-- =============================================
CREATE PROCEDURE [dbo].[sp_DeleteUserTableConfig]
    @UserId INT,
    @TableKey NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    -- Resolve the table
    DECLARE @TableId INT = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey);
    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    DECLARE @Now DATETIME = GETUTCDATE();

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Audit the values being removed
        INSERT INTO dbo.UserTablePreferencesHistory
            (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
        SELECT
            UserId, TableId, PreferencesJson, SchemaVersion, Revision, 'DELETE', @Now
        FROM dbo.UserTablePreferences
        WHERE UserId = @UserId AND TableId = @TableId;

        -- Delete the preferences (a no-op when nothing exists)
        DELETE FROM dbo.UserTablePreferences
        WHERE UserId = @UserId AND TableId = @TableId;

        DECLARE @DeletedRows INT = @@ROWCOUNT;

        COMMIT TRANSACTION;
        SELECT @DeletedRows AS DeletedRows, @Now AS DeletedAt;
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
