-- =============================================
-- sp_SaveUserTablePreferences
-- Saves a user's preferences with optimistic concurrency on Revision
-- Outcomes: SAVED | CONFLICT
-- =============================================
CREATE PROCEDURE [dbo].[sp_SaveUserTablePreferences]
    @UserId INT,
    @TableKey NVARCHAR(100),
    @PreferencesJson NVARCHAR(MAX),
    @SchemaVersion INT = 1,
    @ExpectedRevision INT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PreferencesJson IS NULL OR ISJSON(@PreferencesJson) = 0
    BEGIN
        RAISERROR('PreferencesJson must be valid JSON.', 16, 1);
        RETURN;
    END

    IF @ExpectedRevision IS NULL
    BEGIN
        RAISERROR('ExpectedRevision is required.', 16, 1);
        RETURN;
    END

    DECLARE @TableId INT = (SELECT Id FROM dbo.TableDefinitions WHERE TableKey = @TableKey AND TableKey<>N'LabRequests' AND IsActive = 1);
    IF @TableId IS NULL
    BEGIN
        RAISERROR('TableKey not found: %s', 16, 1, @TableKey);
        RETURN;
    END

    DECLARE @Now DATETIME = GETUTCDATE();

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @CurrentRevision INT = NULL;
        DECLARE @CurrentUpdatedAt DATETIME = NULL;

        SELECT
            @CurrentRevision = Revision,
            @CurrentUpdatedAt = UpdatedAt
        FROM dbo.UserTablePreferences WITH (UPDLOCK, HOLDLOCK)
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId;

        IF @CurrentRevision IS NULL
        BEGIN
            IF @ExpectedRevision <> 0
            BEGIN
                COMMIT TRANSACTION;
                SELECT 'CONFLICT' AS Outcome, 0 AS Revision, CAST(NULL AS DATETIME) AS UpdatedAt;
                RETURN;
            END

            INSERT INTO dbo.UserTablePreferences
                (UserId, TableId, PreferencesJson, SchemaVersion, Revision, CreatedAt, UpdatedAt)
            VALUES
                (@UserId, @TableId, @PreferencesJson, @SchemaVersion, 1, @Now, @Now);

            INSERT INTO dbo.UserTablePreferencesHistory
                (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
            VALUES
                (@UserId, @TableId, @PreferencesJson, @SchemaVersion, 1, 'INSERT', @Now);

            COMMIT TRANSACTION;
            SELECT 'SAVED' AS Outcome, 1 AS Revision, @Now AS UpdatedAt;
            RETURN;
        END

        IF @CurrentRevision <> @ExpectedRevision
        BEGIN
            COMMIT TRANSACTION;
            SELECT 'CONFLICT' AS Outcome, @CurrentRevision AS Revision, @CurrentUpdatedAt AS UpdatedAt;
            RETURN;
        END

        DECLARE @NewRevision INT = @CurrentRevision + 1;

        UPDATE dbo.UserTablePreferences
        SET PreferencesJson = @PreferencesJson,
            SchemaVersion = @SchemaVersion,
            Revision = @NewRevision,
            UpdatedAt = @Now
        WHERE OrganizationId IS NULL AND AccessMask=0 AND UserId = @UserId AND TableId = @TableId;

        INSERT INTO dbo.UserTablePreferencesHistory
            (UserId, TableId, PreferencesJson, SchemaVersion, Revision, ChangeType, ChangedAt)
        VALUES
            (@UserId, @TableId, @PreferencesJson, @SchemaVersion, @NewRevision, 'UPDATE', @Now);

        COMMIT TRANSACTION;
        SELECT 'SAVED' AS Outcome, @NewRevision AS Revision, @Now AS UpdatedAt;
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
