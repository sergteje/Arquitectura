using System.Data.Common;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.AspNetCore;
using BuildingBlocks.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Modules.Auth.Infrastructure.Persistence;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.Weather.Infrastructure.Persistence;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Persistence;

/// <summary>A factory whose connection always fails, standing in for a SQL Server failure.</summary>
public sealed class ThrowingConnectionFactory : IDbConnectionFactory
{
    /// <summary>Throws before any command runs.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    public DbConnection CreateConnection() => throw new InvalidOperationException("Invalid column name 'Salary'.");
}

/// <summary>A factory that reports cancellation, so the mapper must never run.</summary>
public sealed class CancellingConnectionFactory : IDbConnectionFactory
{
    /// <summary>Throws a cancellation before any command runs.</summary>
    /// <returns>Never returns.</returns>
    /// <exception cref="OperationCanceledException">Always.</exception>
    public DbConnection CreateConnection() => throw new OperationCanceledException("aborted");
}

/// <summary>Records every entry so a test can assert what reached the log sink.</summary>
/// <typeparam name="T">The logger category.</typeparam>
public sealed class RecordingLogger<T> : ILogger<T>
{
    /// <summary>Gets the recorded entries.</summary>
    public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, exception));
}

/// <summary>
/// The repository half of the SQL classification contract: a failure is logged with its stack trace,
/// answered with a fixed message, and a module keeps its own code when the number is unrecognized.
/// </summary>
public class RepositoryFailureClassificationTests
{
    /// <summary>
    /// GIVEN an availability fault (a server that rejects the login)
    /// WHEN it is classified and projected to HTTP
    /// THEN it MUST be a 500, because the request itself was fine.
    /// </summary>
    [Theory]
    [InlineData(53)]
    [InlineData(18456)]
    public void AvailabilityFault_ShouldBeFiveHundred(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        ResultStatus.Map(error).Should().Be(500);
    }

    /// <summary>
    /// GIVEN a repository whose connection fails with server text
    /// WHEN it runs a query
    /// THEN it MUST log the exception at error level, return a fixed message and never forward the
    /// server text, so Seq keeps the detail and the client does not.
    /// </summary>
    [Fact]
    public async Task UserRepository_ShouldLogTheExceptionAndHideTheServerText()
    {
        var logger = new RecordingLogger<UserRepository>();
        var repository = new UserRepository(new ThrowingConnectionFactory(), logger);

        var result = await repository.GetByEmailAsync("user@example.com", TestContext.Current.CancellationToken);

        var error = result.Match(_ => throw new Xunit.Sdk.XunitException("expected a failure"), captured => captured);
        error.Code.Should().Be("DATABASE_ERROR");
        error.Message.Should().NotContain("Salary");
        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Level.Should().Be(LogLevel.Error);
        logger.Entries[0].Exception.Should().BeOfType<InvalidOperationException>();
    }

    /// <summary>
    /// GIVEN the same failure through a module that owns its error codes
    /// WHEN it is classified
    /// THEN the module code MUST survive, because the number has no known classification.
    /// </summary>
    [Fact]
    public async Task DataTableRepository_ShouldKeepItsOwnCodeAndLogTheException()
    {
        var logger = new RecordingLogger<DataTableRepository>();
        var repository = new DataTableRepository(new ThrowingConnectionFactory(), logger);

        var result = await repository.GetDefinitionsAsync(TestContext.Current.CancellationToken);

        var error = result.Match(_ => throw new Xunit.Sdk.XunitException("expected a failure"), captured => captured);
        error.Code.Should().Be("CONFIG_ERROR");
        logger.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task WeatherRepositoryPreservesDatabaseFailureInsteadOfMissingForecastDuringRailwayProjection()
    {
        var logger = new RecordingLogger<WeatherForecastRepository>();
        var repository = new WeatherForecastRepository(new ThrowingConnectionFactory(), logger);
        var token = TestContext.Current.CancellationToken;
        var loaded = await repository.GetByIdAsync(1, token);
        var updated = await repository.UpdateAsync(1, new global::Modules.Weather.Contracts.WeatherForecastDto
        {
            Date = new DateOnly(2026, 12, 26), TemperatureC = 12, Summary = "fixture"
        }, new byte[8], token);
        var deleted = await repository.DeleteAsync(1, new byte[8], token);

        foreach (var error in new[]
        {
            loaded.Match(_ => throw new Xunit.Sdk.XunitException("expected a failure"), captured => captured),
            updated.Match(_ => throw new Xunit.Sdk.XunitException("expected a failure"), captured => captured),
            deleted.Match(() => throw new Xunit.Sdk.XunitException("expected a failure"), captured => captured)
        })
        {
            error.Code.Should().Be("DATABASE_ERROR");
            error.Message.Should().NotContain("Salary");
        }
        logger.Entries.Should().HaveCount(3).And.OnlyContain(entry => entry.Level == LogLevel.Error
            && entry.Exception is InvalidOperationException);
    }

    /// <summary>
    /// GIVEN a caller that cancels
    /// WHEN the repository runs
    /// THEN the cancellation MUST propagate and the mapper MUST NOT run, so no cancellation is ever
    /// logged as a database failure.
    /// </summary>
    [Fact]
    public async Task Repositories_ShouldRethrowCancellationWithoutLogging()
    {
        var weatherLogger = new RecordingLogger<WeatherForecastRepository>();
        var userLogger = new RecordingLogger<UserRepository>();

        var weather = () => new WeatherForecastRepository(new CancellingConnectionFactory(), weatherLogger)
            .GetByIdAsync(1, TestContext.Current.CancellationToken);
        var user = () => new UserRepository(new CancellingConnectionFactory(), userLogger)
            .GetByEmailAsync("user@example.com", TestContext.Current.CancellationToken);

        await weather.Should().ThrowAsync<OperationCanceledException>();
        await user.Should().ThrowAsync<OperationCanceledException>();
        weatherLogger.Entries.Should().BeEmpty();
        userLogger.Entries.Should().BeEmpty();
    }
}
