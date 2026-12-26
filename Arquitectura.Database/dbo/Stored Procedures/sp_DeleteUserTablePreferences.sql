-- =============================================
-- sp_DeleteUserTablePreferences
-- Deletes a user's preferences and records the change in the audit history
-- =============================================
CREATE PROCEDURE [dbo].[sp_DeleteUserTablePreferences]
    @UserId INT,
    @TableKey NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TableId INT = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey AND TableKey<>N'LabRequests' AND IsActive = 1);
    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    DECLARE @Now DATETIME = GETUTCDATE();

    BEGIN TRY
        BEGIN TRANSACTION;

        INSERT INTO dbo.UserTablePreferencesHistory
            (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
        SELECT
            UserId, TableId, PreferencesJson, SchemaVersion, Revision, 'DELETE', @Now
        FROM dbo.UserTablePreferences
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId;

        DELETE FROM dbo.UserTablePreferences
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId;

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
