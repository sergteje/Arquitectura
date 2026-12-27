-- Status: 0 = success, 1 = not found, 2 = concurrency conflict.
CREATE PROCEDURE dbo.WeatherForecast_Delete
    @Id INT,
    @ExpectedVersion VARBINARY(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Status INT, @CurrentVersion BINARY(8);
    BEGIN TRANSACTION;

    SELECT @CurrentVersion = Version
    FROM dbo.WeatherForecasts WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @Id;

    IF @CurrentVersion IS NULL
        SET @Status = 1;
    ELSE IF @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion) <> 8 OR @CurrentVersion <> @ExpectedVersion
        SET @Status = 2;
    ELSE
    BEGIN
        DELETE FROM dbo.WeatherForecasts
        WHERE Id = @Id AND Version = @ExpectedVersion;

        SET @Status = CASE WHEN @@ROWCOUNT = 1 THEN 0 ELSE 2 END;
    END;

    COMMIT TRANSACTION;

    SELECT @Status;
END
