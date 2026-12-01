using System.Collections.Frozen;
using BuildingBlocks.Abstractions.Errors;
using Microsoft.Data.SqlClient;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Turns a database failure into a client-safe <see cref="Error"/>.
/// </summary>
/// <remarks>
/// The SQL Server error number selects a stable code, so a missing stored procedure, a deadlock and a
/// value the server cannot store are distinguishable from the outside. Nothing the server says reaches
/// the returned error: the exception is logged by the caller, which is the only place that sees its
/// text.
/// <para>
/// The table is a pure function of the number. Severity (<c>SqlException.Class</c>) is deliberately not
/// consulted: it is not reproducible in a unit test, and an unknown failure is better reported by the
/// module that knows its own domain. The "database unavailable" bucket includes every number
/// <c>SqlConfigurableRetryFactory.BaselineTransientErrors</c> reports in Microsoft.Data.SqlClient 8.0,
/// so a failure the driver would retry is always named instead of falling back.
/// </para>
/// </remarks>
public static class SqlErrorClassification
{
    /// <summary>
    /// The classification table. One entry per number keeps a new failure a one-line change, and the
    /// comments group the numbers by the question they answer for the caller.
    /// </summary>
    private static readonly FrozenDictionary<int, Func<Error>> ByNumber =
        new Dictionary<int, Func<Error>>
        {
            // The statement needs a stored procedure that is not deployed.
            [2812] = CommonErrors.DatabaseProcedureMissing,

            // The statement reads or writes a column that does not exist.
            [207] = CommonErrors.DatabaseColumnMissing,

            // The statement needs a table, view or function that does not exist.
            [208] = CommonErrors.DatabaseObjectMissing,

            // The caller's data broke a unique key, a foreign key, a check constraint, or it lost a
            // snapshot-isolation race.
            [2627] = CommonErrors.DatabaseConstraintViolation,
            [2601] = CommonErrors.DatabaseConstraintViolation,
            [547] = CommonErrors.DatabaseConstraintViolation,
            [3960] = CommonErrors.DatabaseConstraintViolation,

            // The request carried a value the database cannot store.
            [241] = CommonErrors.DatabaseDataInvalid,
            [242] = CommonErrors.DatabaseDataInvalid,
            [245] = CommonErrors.DatabaseDataInvalid,
            [515] = CommonErrors.DatabaseDataInvalid,
            [8114] = CommonErrors.DatabaseDataInvalid,
            [8115] = CommonErrors.DatabaseDataInvalid,
            [8152] = CommonErrors.DatabaseDataInvalid,
            [2628] = CommonErrors.DatabaseDataInvalid,

            // Our SQL does not match the schema it runs against: a syntax error, an unbound
            // identifier, or a procedure/parameter mismatch. The caller cannot fix any of these.
            [102] = CommonErrors.DatabaseQueryInvalid,
            [105] = CommonErrors.DatabaseQueryInvalid,
            [156] = CommonErrors.DatabaseQueryInvalid,
            [201] = CommonErrors.DatabaseQueryInvalid,
            [206] = CommonErrors.DatabaseQueryInvalid,
            [213] = CommonErrors.DatabaseQueryInvalid,
            [4104] = CommonErrors.DatabaseQueryInvalid,
            [8144] = CommonErrors.DatabaseQueryInvalid,
            [8145] = CommonErrors.DatabaseQueryInvalid,

            // The login or the procedure owner lacks a grant.
            [229] = CommonErrors.DatabasePermissionDenied,
            [230] = CommonErrors.DatabasePermissionDenied,
            [262] = CommonErrors.DatabasePermissionDenied,
            [300] = CommonErrors.DatabasePermissionDenied,
            [916] = CommonErrors.DatabasePermissionDenied,
            [15151] = CommonErrors.DatabasePermissionDenied,
            [15247] = CommonErrors.DatabasePermissionDenied,

            // The client gave up: -2 is a command timeout, 1222 a lock request timeout.
            [-2] = CommonErrors.DatabaseTimeout,
            [1222] = CommonErrors.DatabaseTimeout,

            // SQL Server picked this statement as the deadlock victim; the work was rolled back.
            [1205] = CommonErrors.DatabaseDeadlock,

            // The server is not serving us: transport, login, availability, failover, throttling,
            // resource exhaustion, or a log that cannot be written.
            [20] = CommonErrors.DatabaseUnavailable,
            [40] = CommonErrors.DatabaseUnavailable,
            [53] = CommonErrors.DatabaseUnavailable,
            [64] = CommonErrors.DatabaseUnavailable,
            [233] = CommonErrors.DatabaseUnavailable,
            [622] = CommonErrors.DatabaseUnavailable,
            [623] = CommonErrors.DatabaseUnavailable,
            [701] = CommonErrors.DatabaseUnavailable,
            [824] = CommonErrors.DatabaseUnavailable,
            [825] = CommonErrors.DatabaseUnavailable,
            [926] = CommonErrors.DatabaseUnavailable,
            [945] = CommonErrors.DatabaseUnavailable,
            [997] = CommonErrors.DatabaseUnavailable,
            [1204] = CommonErrors.DatabaseUnavailable,
            [4060] = CommonErrors.DatabaseUnavailable,
            [4221] = CommonErrors.DatabaseUnavailable,
            [9001] = CommonErrors.DatabaseUnavailable,
            [9002] = CommonErrors.DatabaseUnavailable,
            [10053] = CommonErrors.DatabaseUnavailable,
            [10054] = CommonErrors.DatabaseUnavailable,
            [10060] = CommonErrors.DatabaseUnavailable,
            [11001] = CommonErrors.DatabaseUnavailable,
            [10928] = CommonErrors.DatabaseUnavailable,
            [10929] = CommonErrors.DatabaseUnavailable,
            [18401] = CommonErrors.DatabaseUnavailable,
            [18452] = CommonErrors.DatabaseUnavailable,
            [18456] = CommonErrors.DatabaseUnavailable,
            [18487] = CommonErrors.DatabaseUnavailable,
            [18488] = CommonErrors.DatabaseUnavailable,
            [40143] = CommonErrors.DatabaseUnavailable,
            [40197] = CommonErrors.DatabaseUnavailable,
            [40501] = CommonErrors.DatabaseUnavailable,
            [40540] = CommonErrors.DatabaseUnavailable,
            [40613] = CommonErrors.DatabaseUnavailable,
            [42108] = CommonErrors.DatabaseUnavailable,
            [42109] = CommonErrors.DatabaseUnavailable,
            [49918] = CommonErrors.DatabaseUnavailable,
            [49919] = CommonErrors.DatabaseUnavailable,
            [49920] = CommonErrors.DatabaseUnavailable
        }.ToFrozenDictionary();

    /// <summary>
    /// The codes whose cause no further attempt can change: the deployed schema does not match the code,
    /// or the login lacks a grant. Retrying them only doubles the latency and the log noise.
    /// </summary>
    private static readonly FrozenSet<string> PermanentCodes = new[]
    {
        "DATABASE_PROCEDURE_MISSING",
        "DATABASE_COLUMN_MISSING",
        "DATABASE_OBJECT_MISSING",
        "DATABASE_QUERY_INVALID",
        "DATABASE_PERMISSION_DENIED"
    }.ToFrozenSet(StringComparer.Ordinal);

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

        return exception switch
        {
            SqlException sql => Classify(sql.Number, fallback),
            TimeoutException => CommonErrors.DatabaseTimeout(),
            _ => fallback()
        };
    }

    /// <summary>Classifies a SQL Server error number.</summary>
    /// <param name="number">The error number reported by SQL Server.</param>
    /// <param name="fallback">Builds the error when the number has no known classification.</param>
    /// <returns>The classified error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fallback"/> is <c>null</c>.</exception>
    public static Error Classify(int number, Func<Error> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);

        return ByNumber.TryGetValue(number, out var factory) ? factory() : fallback();
    }

    /// <summary>
    /// Gets whether the failure is permanent, so another attempt cannot change its outcome.
    /// </summary>
    /// <param name="error">The classified error.</param>
    /// <returns>
    /// <c>true</c> for a deployment or permission fault the retry policy must not repeat; <c>false</c>
    /// for anything else, so an unknown code keeps being retried.
    /// </returns>
    public static bool IsPermanent(Error error) => PermanentCodes.Contains(error.Code);
}
