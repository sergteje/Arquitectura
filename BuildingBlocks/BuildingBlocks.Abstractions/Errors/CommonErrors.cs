using ResulTus;

namespace BuildingBlocks.Abstractions.Errors;

/// <summary>
/// Cross-cutting errors shared by the modules.
/// </summary>
/// <remarks>
/// A database failure carries a stable code chosen by the SQL classification in
/// <c>BuildingBlocks.Infrastructure</c>. None of these messages includes the server text: the
/// exception itself is logged, and the client only learns which class of failure happened.
/// <para>
/// A fault the client cannot fix (a missing procedure, column or object, an unreachable server) is
/// <see cref="ErrorType.Unexpected"/> so it projects as 500 instead of blaming the request. A broken
/// data rule is <see cref="ErrorType.Conflict"/> so it projects as 409.
/// </para>
/// </remarks>
[ResultErrors]
public static partial class CommonErrors
{
    /// <summary>A database operation failed for a reason the classifier does not recognize.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("DATABASE_ERROR", ErrorType.Failure, "The database operation failed.")]
    public static partial Error DatabaseError();

    /// <summary>The operation needs a stored procedure that does not exist.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_PROCEDURE_MISSING", ErrorType.Unexpected, "A required database procedure is missing.")]
    public static partial Error DatabaseProcedureMissing();

    /// <summary>A column the operation reads or writes does not exist.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_COLUMN_MISSING", ErrorType.Unexpected, "A required database column is missing.")]
    public static partial Error DatabaseColumnMissing();

    /// <summary>A table, view or function the operation needs does not exist.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_OBJECT_MISSING", ErrorType.Unexpected, "A required database object is missing.")]
    public static partial Error DatabaseObjectMissing();

    /// <summary>The operation violates a unique key or a constraint.</summary>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("DATABASE_CONSTRAINT_VIOLATION", ErrorType.Conflict, "The operation conflicts with existing data.")]
    public static partial Error DatabaseConstraintViolation();

    /// <summary>The database cannot be reached or it rejected the login.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_UNAVAILABLE", ErrorType.Unexpected, "The database is unavailable.")]
    public static partial Error DatabaseUnavailable();
}
