using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Infrastructure.Persistence;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class WeatherRepositoryContractTests
{
    private static WeatherForecastDto Forecast() => new()
    {
        Date = new DateOnly(2026, 12, 27),
        TemperatureC = 15,
        Summary = "Fixture"
    };

    [Theory]
    [InlineData(0, -1)]
    [InlineData(0, 7)]
    [InlineData(99, 8)]
    public async Task InvalidUpdateReceiptCannotBecomeFalseSuccess(int status, int byteCount)
    {
        var token = TestContext.Current.CancellationToken;
        var expectedVersion = Convert.FromHexString("0011223344556677");
        object version = byteCount < 0 ? DBNull.Value : new byte[byteCount];
        using var fixture = new LabRequestSqlFixture(
            [("Status", typeof(int), status), ("Version", typeof(byte[]), version)]);
        var repository = new WeatherForecastRepository(fixture.ConnectionFactory, new RecordingLogger<WeatherForecastRepository>());

        var result = await repository.UpdateAsync(42, Forecast(), expectedVersion, token);

        var error = result.ShouldFail();
        error.Code.Should().Be("WEATHERFORECAST_WRITE_ERROR");
        error.Type.Should().Be(ErrorType.Unexpected);
        fixture.Value("Id").Should().Be(42);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(expectedVersion);
    }

    [Theory]
    [InlineData(42, -1)]
    [InlineData(42, 7)]
    [InlineData(0, 8)]
    public async Task InvalidCreateReceiptCannotBecomeFalseSuccess(int id, int byteCount)
    {
        var token = TestContext.Current.CancellationToken;
        object version = byteCount < 0 ? DBNull.Value : new byte[byteCount];
        using var fixture = new LabRequestSqlFixture(
            [("Id", typeof(int), id), ("Version", typeof(byte[]), version)]);
        var repository = new WeatherForecastRepository(fixture.ConnectionFactory, new RecordingLogger<WeatherForecastRepository>());

        var error = (await repository.CreateAsync(Forecast(), token)).ShouldFail();

        error.Code.Should().Be("WEATHERFORECAST_WRITE_ERROR");
        error.Type.Should().Be(ErrorType.Unexpected);
    }

    [Fact]
    public async Task CreateReturnsOpaqueVersionAndBindsExactProcedureParameters()
    {
        var token = TestContext.Current.CancellationToken;
        var version = Convert.FromHexString("8899AABBCCDDEEFF");
        using var fixture = new WeatherSqlFixture(Table([("Id", typeof(int)), ("Version", typeof(byte[]))], [42, version]));
        var forecast = Forecast();

        var created = (await fixture.Repository.CreateAsync(forecast, token)).ShouldSucceed();

        AssertForecast(created, 42, forecast, "8899AABBCCDDEEFF");
        fixture.AssertCommand("dbo.WeatherForecast_Create", token);
        AssertWriteParameters(fixture, forecast);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "WEATHERFORECAST_NOT_FOUND")]
    [InlineData(2, "WEATHERFORECAST_CONFLICT")]
    public async Task UpdateBindsExpectedVersionAndMapsRealReceipt(int status, string? errorCode)
    {
        var token = TestContext.Current.CancellationToken;
        var expectedVersion = Convert.FromHexString("0011223344556677");
        var newVersion = Convert.FromHexString("8899AABBCCDDEEFF");
        using var fixture = new WeatherSqlFixture(Table([("Status", typeof(int)), ("Version", typeof(byte[]))], [status, newVersion]));
        var forecast = Forecast();

        var result = await fixture.Repository.UpdateAsync(42, forecast, expectedVersion, token);

        if (errorCode is null)
        {
            AssertForecast(result.ShouldSucceed(), 42, forecast, "8899AABBCCDDEEFF");
        }
        else
        {
            var error = result.ShouldFail();
            error.Code.Should().Be(errorCode);
            error.Type.Should().Be(status == 1 ? ErrorType.NotFound : ErrorType.Conflict);
        }
        fixture.AssertCommand("dbo.WeatherForecast_Update", token);
        fixture.Value("Id").Should().Be(42);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(expectedVersion);
        AssertWriteParameters(fixture, forecast);
    }

    [Theory]
    [InlineData("Sunny", true)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    public async Task GetByIdProjectsRowsAndReturnsMissingOnlyForNoRow(string? summary, bool found)
    {
        var token = TestContext.Current.CancellationToken;
        var table = ForecastRows();
        if (found)
            table.Rows.Add(42, new DateTime(2026, 12, 27), 15, (object?)summary ?? DBNull.Value,
                Convert.FromHexString("0011223344556677"));
        using var fixture = new WeatherSqlFixture(table);

        var result = await fixture.Repository.GetByIdAsync(42, token);

        if (found)
        {
            var expected = Forecast();
            expected.Summary = summary ?? string.Empty;
            AssertForecast(result.ShouldSucceed(), 42, expected, "0011223344556677");
        }
        else
        {
            var error = result.ShouldFail();
            error.Code.Should().Be("WEATHERFORECAST_NOT_FOUND");
            error.Type.Should().Be(ErrorType.NotFound);
        }
        fixture.AssertCommand("dbo.WeatherForecast_GetById", token);
        fixture.Value("Id").Should().Be(42);
    }

    [Fact]
    public async Task GetAllProjectsMultipleResultSetsAndPreservesPaging()
    {
        var token = TestContext.Current.CancellationToken;
        var table = ForecastRows();
        table.Rows.Add(42, new DateTime(2026, 12, 27), 15, "Fixture", Convert.FromHexString("0011223344556677"));
        table.Rows.Add(43, new DateTime(2026, 12, 28), -2, DBNull.Value, Convert.FromHexString("8899AABBCCDDEEFF"));
        using var fixture = new WeatherSqlFixture(table, Table([("TotalCount", typeof(int))], [51]));

        var page = (await fixture.Repository.GetAllAsync(new PaginationRequest { Page = 3, PageSize = 2 }, token)).ShouldSucceed();

        page.Page.Should().Be(3);
        page.PageSize.Should().Be(2);
        page.TotalCount.Should().Be(51);
        page.Items.Should().HaveCount(2);
        AssertForecast(page.Items[0], 42, Forecast(), "0011223344556677");
        AssertForecast(page.Items[1], 43, new WeatherForecastDto
        {
            Date = new DateOnly(2026, 12, 28), TemperatureC = -2, Summary = string.Empty
        }, "8899AABBCCDDEEFF");
        fixture.AssertCommand("dbo.WeatherForecast_GetAll", token);
        fixture.Value("Page").Should().Be(3);
        fixture.Value("PageSize").Should().Be(2);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "WEATHERFORECAST_NOT_FOUND")]
    [InlineData(2, "WEATHERFORECAST_CONFLICT")]
    [InlineData(99, "WEATHERFORECAST_WRITE_ERROR")]
    public async Task DeleteMapsScalarStatusAndBindsOpaqueVersion(int status, string? errorCode)
    {
        var token = TestContext.Current.CancellationToken;
        var expectedVersion = Convert.FromHexString("0011223344556677");
        using var fixture = new WeatherSqlFixture { Scalar = status };

        var result = await fixture.Repository.DeleteAsync(42, expectedVersion, token);

        if (errorCode is null)
            result.ShouldSucceed();
        else
            result.ShouldFail().Code.Should().Be(errorCode);
        fixture.AssertCommand("dbo.WeatherForecast_Delete", token);
        fixture.Value("Id").Should().Be(42);
        ((byte[])fixture.Value("ExpectedVersion")).Should().Equal(expectedVersion);
    }

    [Fact]
    public async Task CommandFailureKeepsSafeDatabaseErrorAndOriginalExceptionInLog()
    {
        var token = TestContext.Current.CancellationToken;
        var failure = new InvalidOperationException("fixture server detail");
        using var fixture = new WeatherSqlFixture(ForecastRows()) { CommandFailure = failure };

        var error = (await fixture.Repository.GetByIdAsync(42, token)).ShouldFail();

        error.Code.Should().Be("DATABASE_ERROR");
        error.Message.Should().NotContain("fixture server detail");
        var entry = fixture.Logger.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Exception.Should().BeSameAs(failure);
        fixture.AssertCommand("dbo.WeatherForecast_GetById", token);
    }

    [Fact]
    public async Task CommandCancellationPropagatesWithoutBeingLoggedAsDatabaseFailure()
    {
        using var caller = new CancellationTokenSource();
        using var fixture = new WeatherSqlFixture(ForecastRows()) { CancelOnRead = caller };

        var operation = () => fixture.Repository.GetByIdAsync(42, caller.Token);

        await operation.Should().ThrowAsync<OperationCanceledException>();
        caller.IsCancellationRequested.Should().BeTrue();
        fixture.Logger.Entries.Should().BeEmpty();
        fixture.AssertCommand("dbo.WeatherForecast_GetById", caller.Token);
    }

    private static void AssertForecast(WeatherForecastDto actual, int id, WeatherForecastDto expected, string version)
    {
        actual.Id.Should().Be(id);
        actual.Date.Should().Be(expected.Date);
        actual.TemperatureC.Should().Be(expected.TemperatureC);
        actual.Summary.Should().Be(expected.Summary);
        actual.Version.Should().Be(version);
    }

    private static void AssertWriteParameters(WeatherSqlFixture fixture, WeatherForecastDto forecast)
    {
        fixture.Value("Date").Should().Be(forecast.Date.ToDateTime(TimeOnly.MinValue));
        fixture.Value("TemperatureC").Should().Be(forecast.TemperatureC);
        fixture.Value("Summary").Should().Be(forecast.Summary);
    }

    private static DataTable ForecastRows() => Table([
        ("Id", typeof(int)), ("Date", typeof(DateTime)), ("TemperatureC", typeof(int)),
        ("Summary", typeof(string)), ("Version", typeof(byte[]))]);

    private static DataTable Table((string Name, Type Type)[] columns, params object[][] rows)
    {
        var table = new DataTable();
        foreach (var column in columns)
            table.Columns.Add(column.Name, column.Type);
        foreach (var row in rows)
            table.Rows.Add(row);
        return table;
    }

    // Real Dapper parameter binding and result projection over in-memory SQL contracts.
    // The SqlCommand owns only a parameter collection; no SqlConnection is created.
    private sealed class WeatherSqlFixture : IDisposable
    {
        private readonly DataTable[] _tables;
        private readonly SqlCommand _parameters = new();
        private readonly Mock<DbCommand> _command = new();
        private readonly List<CancellationToken> _commandTokens = [];

        public RecordingLogger<WeatherForecastRepository> Logger { get; } = new();
        public WeatherForecastRepository Repository { get; }
        public object? Scalar { get; init; }
        public Exception? CommandFailure { get; init; }
        public CancellationTokenSource? CancelOnRead { get; init; }

        public WeatherSqlFixture(params DataTable[] tables)
        {
            _tables = tables;
            _command.SetupAllProperties();
            _command.Protected().Setup<DbParameterCollection>("DbParameterCollection").Returns(_parameters.Parameters);
            _command.Protected().Setup<DbParameter>("CreateDbParameter").Returns(() => new SqlParameter());
            _command.Protected().Setup<Task<DbDataReader>>("ExecuteDbDataReaderAsync",
                ItExpr.IsAny<CommandBehavior>(), ItExpr.IsAny<CancellationToken>())
                .Returns((CommandBehavior _, CancellationToken token) =>
                {
                    _commandTokens.Add(token);
                    if (CommandFailure is { } failure)
                        return Task.FromException<DbDataReader>(failure);
                    if (CancelOnRead is { } cancellation)
                    {
                        cancellation.Cancel();
                        return Task.FromCanceled<DbDataReader>(cancellation.Token);
                    }
                    return Task.FromResult<DbDataReader>(new DataTableReader(_tables));
                });
            _command.Setup(command => command.ExecuteScalarAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    _commandTokens.Add(token);
                    return Task.FromResult(Scalar);
                });
            var connection = new Mock<DbConnection>();
            connection.SetupGet(x => x.State).Returns(ConnectionState.Open);
            connection.Setup(x => x.OpenAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            connection.Protected().Setup<DbCommand>("CreateDbCommand").Returns(_command.Object);
            var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
            factory.Setup(x => x.CreateConnection()).Returns(connection.Object);
            Repository = new WeatherForecastRepository(factory.Object, Logger);
        }

        public object Value(string name) => _parameters.Parameters[name].Value!;

        public void AssertCommand(string procedure, CancellationToken token)
        {
            _command.Object.CommandText.Should().Be(procedure);
            _command.Object.CommandType.Should().Be(CommandType.StoredProcedure);
            _commandTokens.Should().ContainSingle().Which.Should().Be(token);
        }

        public void Dispose()
        {
            _parameters.Dispose();
            foreach (var table in _tables)
                table.Dispose();
        }
    }

}
