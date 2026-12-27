-- Status: 0 = success, 1 = not found, 2 = concurrency conflict.
CREATE PROCEDURE dbo.WeatherForecast_Update
    @Id INT,
    @Date DATETIME,
    @TemperatureC INT,
    @Summary NVARCHAR(500),
    @ExpectedVersion VARBINARY(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @Status INT, @CurrentVersion BINARY(8);
    DECLARE @Updated TABLE (Version BINARY(8) NOT NULL);

    BEGIN TRANSACTION;

    -- Keep the identity/range locked from classification through the CAS.
    SELECT @CurrentVersion = Version
    FROM dbo.WeatherForecasts WITH (UPDLOCK, HOLDLOCK)
    WHERE Id = @Id;

    IF @CurrentVersion IS NULL
        SET @Status = 1;
    ELSE IF @ExpectedVersion IS NULL OR DATALENGTH(@ExpectedVersion) <> 8 OR @CurrentVersion <> @ExpectedVersion
        SET @Status = 2;
    ELSE
    BEGIN
        UPDATE dbo.WeatherForecasts
        SET Date = @Date, TemperatureC = @TemperatureC, Summary = @Summary, UpdatedAt = GETDATE()
        OUTPUT inserted.Version INTO @Updated (Version)
        WHERE Id = @Id AND Version = @ExpectedVersion;

        SET @Status = CASE WHEN @@ROWCOUNT = 1 THEN 0 ELSE 2 END;
    END;

    COMMIT TRANSACTION;

    SELECT @Status AS Status, (SELECT Version FROM @Updated) AS Version;
END
