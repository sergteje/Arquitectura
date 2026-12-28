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
    /// GIVEN a client command timeout (-2) or a lock request timeout (1222)
    /// WHEN the failure is classified
    /// THEN it MUST be a timeout, so the caller learns it can retry instead of reading
    /// "your request was invalid".
    /// </summary>
    [Theory]
    [InlineData(-2)]
    [InlineData(1222)]
    public void Timeout_ShouldBeA504(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_TIMEOUT");
        error.Type.Should().Be(ErrorType.Timeout);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status504GatewayTimeout);
    }

    /// <summary>
    /// GIVEN a deadlock victim (1205)
    /// WHEN the failure is classified
    /// THEN it MUST stay an infrastructure fault that is retried, never a client error.
    /// </summary>
    [Fact]
    public void Deadlock_ShouldBeRetryableInfrastructure()
    {
        var error = SqlErrorClassification.Classify(1205, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_DEADLOCK");
        error.Type.Should().Be(ErrorType.Unexpected);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// GIVEN data the database cannot store (a conversion, a truncation, a NULL in a non-null column)
    /// WHEN the failure is classified
    /// THEN it MUST be a validation failure, because the request carried the bad value.
    /// </summary>
    [Theory]
    [InlineData(245)]
    [InlineData(515)]
    [InlineData(8114)]
    [InlineData(8152)]
    public void InvalidClientData_ShouldBeA400(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_DATA_INVALID");
        error.Type.Should().Be(ErrorType.Validation);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status400BadRequest);
    }

    /// <summary>
    /// GIVEN a statement the server rejects (syntax, an unbound identifier, a parameter mismatch)
    /// WHEN the failure is classified
    /// THEN it MUST be a deployment fault, because the caller cannot fix our SQL.
    /// </summary>
    [Theory]
    [InlineData(102)]
    [InlineData(105)]
    [InlineData(156)]
    [InlineData(206)]
    [InlineData(201)]
    [InlineData(8144)]
    [InlineData(8145)]
    [InlineData(4104)]
    public void InvalidStatement_ShouldBeServerFault(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_QUERY_INVALID");
        error.Type.Should().Be(ErrorType.Unexpected);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// GIVEN a foreign key or check constraint violation (547)
    /// WHEN the failure is classified
    /// THEN it MUST be a conflict, because the caller's data broke a rule.
    /// </summary>
    [Fact]
    public void ForeignKeyViolation_ShouldBeAConflict()
    {
        var error = SqlErrorClassification.Classify(547, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_CONSTRAINT_VIOLATION");
        error.Type.Should().Be(ErrorType.Conflict);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status409Conflict);
    }

    /// <summary>
    /// GIVEN the server missing, refusing the login, or throttling the request
    /// WHEN each failure is classified
    /// THEN it MUST be one code, because every one of them means "the database is not serving us".
    /// </summary>
    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(53)]
    [InlineData(64)]
    [InlineData(233)]
    [InlineData(997)]
    [InlineData(4060)]
    [InlineData(4221)]
    [InlineData(10053)]
    [InlineData(10054)]
    [InlineData(10060)]
    [InlineData(10928)]
    [InlineData(10929)]
    [InlineData(18456)]
    [InlineData(40143)]
    [InlineData(40197)]
    [InlineData(40501)]
    [InlineData(40540)]
    [InlineData(40613)]
    [InlineData(42108)]
    [InlineData(42109)]
    [InlineData(49918)]
    [InlineData(49919)]
    [InlineData(49920)]
    public void UnreachableOrThrottled_ShouldBeUnavailable(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_UNAVAILABLE");
        error.Type.Should().Be(ErrorType.Unexpected);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// GIVEN a statement the login is not allowed to run
    /// WHEN the failure is classified
    /// THEN it MUST be reported as a server fault, not as 403, because the client is not the one
    /// lacking a grant.
    /// </summary>
    [Theory]
    [InlineData(229)]
    [InlineData(230)]
    [InlineData(262)]
    [InlineData(916)]
    [InlineData(15151)]
    public void PermissionDenied_ShouldNotBlameTheCaller(int number)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_PERMISSION_DENIED");
        error.Type.Should().Be(ErrorType.Unexpected);
        ResultStatus.Map(error).Should().Be(StatusCodes.Status500InternalServerError);
    }

    /// <summary>
    /// GIVEN every error number the driver itself considers transient
    /// WHEN each one is classified
    /// THEN none of them MAY fall back, so a retryable failure is always named.
    /// </summary>
    [Fact]
    public void EveryDriverTransientError_ShouldBeClassified()
    {
        var transient = Microsoft.Data.SqlClient.SqlConfigurableRetryFactory.BaselineTransientErrors;

        transient.Should().NotBeEmpty();
        foreach (var number in transient)
        {
            SqlErrorClassification
                .Classify(number, CommonErrors.DatabaseError)
                .Code.Should()
                .NotBe("DATABASE_ERROR", "error {0} is retryable and must be named", number);
        }
    }

    /// <summary>
    /// GIVEN a client timeout surfaced as a plain exception instead of a <c>SqlException</c>
    /// WHEN it is classified
    /// THEN it MUST be the same timeout code, so the projection does not depend on which layer
    /// gave up.
    /// </summary>
    [Fact]
    public void TimeoutException_ShouldBeClassifiedAsTimeout()
    {
        var error = SqlErrorClassification.Classify(
            new TimeoutException("The operation timed out."),
            CommonErrors.DatabaseError);

        error.Code.Should().Be("DATABASE_TIMEOUT");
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
        error.Type.Should().Be(ErrorType.Unexpected);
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
    [InlineData(50000, StatusCodes.Status500InternalServerError)]
    public void ClassifiedFailure_ShouldProjectToTheExpectedHttpStatus(int number, int expectedStatus)
    {
        var error = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);

        ResultStatus.Map(error).Should().Be(expectedStatus);
    }

    [Fact]
    public void PermanentClassification_UsesOnlyExactDeploymentAndPermissionCodes()
    {
        (int Number, string Code)[] permanent =
        [
            (2812, "DATABASE_PROCEDURE_MISSING"), (207, "DATABASE_COLUMN_MISSING"),
            (208, "DATABASE_OBJECT_MISSING"), (102, "DATABASE_QUERY_INVALID"),
            (229, "DATABASE_PERMISSION_DENIED")
        ];
        foreach (var (number, code) in permanent)
        {
            var classified = SqlErrorClassification.Classify(number, CommonErrors.DatabaseError);
            classified.Code.Should().Be(code);
            SqlErrorClassification.IsPermanent(classified).Should().BeTrue();
            SqlErrorClassification.IsPermanent(Error.Unexpected(code.ToLowerInvariant(), "fixture")).Should().BeFalse();
        }

        foreach (var number in new[] { -2, 1222, 1205, 2627, 245, 4060, 50000 })
            SqlErrorClassification.IsPermanent(SqlErrorClassification.Classify(number, CommonErrors.DatabaseError)).Should().BeFalse();
        SqlErrorClassification.IsPermanent(Error.Unexpected("DATABASE_PERMISSION_DENIED_EXTRA", "fixture")).Should().BeFalse();
    }

    [Fact]
    public void Classify_NullExceptionRejectsBeforeInvokingFallback()
    {
        var calls = 0;
        var error = Assert.Throws<ArgumentNullException>(() => SqlErrorClassification.Classify(null!, () =>
        {
            calls++;
            return CommonErrors.DatabaseError();
        }));
        Assert.Equal("exception", error.ParamName);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Classify_ExceptionRequiresNonNullFallbackEvenForKnownTimeout()
    {
        var error = Assert.Throws<ArgumentNullException>(() =>
            SqlErrorClassification.Classify(new TimeoutException(), null!));
        Assert.Equal("fallback", error.ParamName);
    }

    [Fact]
    public void Classify_NumberRequiresNonNullFallbackEvenForKnownNumber()
    {
        var error = Assert.Throws<ArgumentNullException>(() => SqlErrorClassification.Classify(2812, null!));
        Assert.Equal("fallback", error.ParamName);
    }

    [Fact]
    public void Classify_FallbackIsLazyAndPreservesOnlyTheCallerError()
    {
        var calls = 0;
        var moduleError = Error.Unexpected("MODULE_FALLBACK", "Safe module message.");
        Error Fallback()
        {
            calls++;
            return moduleError;
        }

        SqlErrorClassification.Classify(2812, Fallback).Code.Should().Be("DATABASE_PROCEDURE_MISSING");
        SqlErrorClassification.Classify(new TimeoutException("private server detail"), Fallback)
            .Code.Should().Be("DATABASE_TIMEOUT");
        calls.Should().Be(0);

        SqlErrorClassification.Classify(50000, Fallback).Should().Be(moduleError);
        calls.Should().Be(1);
        SqlErrorClassification.Classify(new InvalidOperationException("private server detail"), Fallback)
            .Should().Be(moduleError);
        calls.Should().Be(2);

        var shared = SqlErrorClassification.Classify(new InvalidOperationException("private server detail"));
        shared.Should().Be(CommonErrors.DatabaseError());
        shared.Message.Should().NotContain("private server detail");
    }
}
