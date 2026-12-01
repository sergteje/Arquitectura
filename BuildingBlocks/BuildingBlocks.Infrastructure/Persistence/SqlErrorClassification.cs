using BuildingBlocks.Abstractions.Errors;
using Microsoft.Data.SqlClient;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Turns a database failure into a client-safe <see cref="Error"/>.
/// </summary>
/// <remarks>
/// The SQL Server error number selects a stable code, so a missing stored procedure and an invalid
/// column name are distinguishable from the outside. Nothing the server says reaches the returned
/// error: the exception is logged by the caller, which is the only place that sees its text.
/// </remarks>
public static class SqlErrorClassification
{
    /// <summary>Classifies an exception with the shared database fallback.</summary>
    /// <param name="exception">The exception captured by the repository.</param>
    /// <returns>The classified error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <c>null</c>.</exception>
    public static Error Classify(Exception exception) => Classify(exception, CommonErrors.DatabaseError);

    /// <summary>Classifies an exception, using <paramref name="fallback"/> for an unrecognized failure.</summary>
    /// <param name="exception">The exception captured by the repository.</param>
    /// <param name="fallback">Builds the error when the failure has no known classification.</param>
    /// <returns>The classified error.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="exception"/> or <paramref name="fallback"/> is <c>null</c>.
    /// </exception>
    public static Error Classify(Exception exception, Func<Error> fallback)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(fallback);

        return exception is SqlException sql ? Classify(sql.Number, fallback) : fallback();
    }

    /// <summary>Classifies a SQL Server error number.</summary>
    /// <param name="number">The error number reported by SQL Server.</param>
    /// <param name="fallback">Builds the error when the number has no known classification.</param>
    /// <returns>The classified error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <c>null</c>.</exception>
    public static Error Classify(int number, Func<Error> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);

        return number switch
        {
            2812 => CommonErrors.DatabaseProcedureMissing(),
            207 => CommonErrors.DatabaseColumnMissing(),
            208 => CommonErrors.DatabaseObjectMissing(),
            2627 or 2601 => CommonErrors.DatabaseConstraintViolation(),
            53 or 4060 or 18456 => CommonErrors.DatabaseUnavailable(),
            _ => fallback()
        };
    }
}
