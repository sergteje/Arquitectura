using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.AspNetCore;
using BuildingBlocks.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Persistence;

/// <summary>
/// The SQL classification contract: a database failure becomes a stable code chosen by its SQL Server
/// error number, and the server text never reaches the client.
/// </summary>
public class SqlErrorClassificationTests
{
    /// <summary>
    /// GIVEN a missing stored procedure (2812) and an invalid column name (207)
    /// WHEN each failure is classified
    /// THEN they MUST produce different codes, so a deployment fault and a schema drift are
    /// distinguishable from the outside.
    /// </summary>
    [Fact]
    public void MissingProcedureAndInvalidColumn_ShouldProduceDifferentCodes()
    {
        var missingProcedure = SqlErrorClassification.Classify(2812, CommonErrors.DatabaseError);
        var invalidColumn = SqlErrorClassification.Classify(207, CommonErrors.DatabaseError);

        missingProcedure.Code.Should().Be("DATABASE_PROCEDURE_MISSING");
        invalidColumn.Code.Should().Be("DATABASE_COLUMN_MISSING");
        missingProcedure.Code.Should().NotBe(invalidColumn.Code);
    }

    /// <summary>
    /// GIVEN a unique-key or unique-index violation (2627, 2601)
    /// WHEN the failure is classified
    /// THEN it MUST be reported as a conflict, because the caller broke a data rule instead of
    /// hitting an infrastructure fault.
    /// </summary>
    [Theory]
    [InlineData(2627)]
    [InlineData(2601)]
    public void ConstraintViolation_ShouldBeAConflict(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_CONSTRAINT_VIOLATION");
        error.Type.Should().Be(ErrorType.Conflict);
    }

    /// <summary>
    /// GIVEN an error number the classifier does not know
    /// WHEN it is classified
    /// THEN the caller's fallback MUST be returned untouched, so a module keeps its own code.
    /// </summary>
    [Fact]
    public void UnrecognizedNumber_ShouldUseTheCallerFallback()
    {
        var error = SqlErrorClassification.Classify(50000, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_ERROR");
        error.Message.Should().Be("The database operation failed.");
    }

    /// <summary>
    /// GIVEN an exception whose message carries SQL Server text (a column or table name)
    /// WHEN the failure is classified
    /// THEN the resulting error MUST NOT carry that text, so RFC 9457 problem details cannot leak
    /// schema internals to the client.
    /// </summary>
    [Fact]
    public void ClientMessage_ShouldNeverCarryServerText()
    {
        const string serverText = "Invalid column name 'Salary'. Invalid object name 'dbo.Employee'.";

        var error = SqlErrorClassification.Classify(
            new InvalidOperationException(serverText),
            CommonErrors.DatabaseError);

        error.Message.Should().NotContain("Salary");
        error.Message.Should().NotContain("dbo.Employee");
        error.Message.Should().Be("The database operation failed.");
    }

    /// <summary>
    /// GIVEN a classified failure that is recognized by number
    /// WHEN the caller supplies a module fallback
    /// THEN the recognized code MUST win, so a missing stored procedure is never reported as a
    /// module-level configuration error.
    /// </summary>
    [Fact]
    public void RecognizedNumber_ShouldWinOverTheFallback()
    {
        var error = SqlErrorClassification.Classify(2812, () => Error.NotFound("MODULE_FALLBACK"));

        error.Code.Should().Be("DATABASE_PROCEDURE_MISSING");
    }

    /// <summary>
    /// GIVEN each classified failure
    /// WHEN it is projected to HTTP
    /// THEN a fault the client cannot fix MUST be a 5xx, and only a broken data rule MAY be a 4xx,
    /// so the API never answers "your request was invalid" to a deployment fault.
    /// </summary>
    [Theory]
    [InlineData(2812, StatusCodes.Status500InternalServerError)]
    [InlineData(207, StatusCodes.Status500InternalServerError)]
    [InlineData(208, StatusCodes.Status500InternalServerError)]
    [InlineData(4060, StatusCodes.Status500InternalServerError)]
    [InlineData(2627, StatusCodes.Status409Conflict)]
    [InlineData(50000, StatusCodes.Status400BadRequest)]
    public void ClassifiedFailure_ShouldProjectToTheExpectedHttpStatus(int number, int expectedStatus)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        ResultStatus.Map(error).Should().Be(expectedStatus);
    }
}
