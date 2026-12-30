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
/// A fault the client cannot fix (a missing procedure, column or object, an invalid statement, a
/// denied permission, an unreachable server) is <see cref="ErrorType.Unexpected"/> so it projects as
/// 500 instead of blaming the request. A broken data rule is <see cref="ErrorType.Conflict"/> (409),
/// invalid client data is <see cref="ErrorType.Validation"/> (400), and an exceeded timeout is
/// <see cref="ErrorType.Timeout"/> (504).
/// </para>
/// </remarks>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class CommonErrors
{
    /// <summary>A database operation failed for a reason the classifier does not recognize.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("DATABASE_ERROR", ErrorType.Unexpected, "The database operation failed.")]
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

    /// <summary>The operation exceeded its command or lock timeout.</summary>
    /// <returns>A timeout error.</returns>
    [ErrorFactory("DATABASE_TIMEOUT", ErrorType.Timeout, "The database operation timed out.")]
    public static partial Error DatabaseTimeout();

    /// <summary>SQL Server chose this statement as a deadlock victim and rolled it back.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_DEADLOCK", ErrorType.Unexpected, "The database detected a deadlock and rolled back the operation.")]
    public static partial Error DatabaseDeadlock();

    /// <summary>The login or the owner of the procedure lacks a permission the statement needs.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_PERMISSION_DENIED", ErrorType.Unexpected, "The database rejected the operation because of insufficient permissions.")]
    public static partial Error DatabasePermissionDenied();

    /// <summary>A statement the operation sends is invalid for the current schema.</summary>
    /// <returns>An unexpected error.</returns>
    [ErrorFactory("DATABASE_QUERY_INVALID", ErrorType.Unexpected, "A database statement required by this operation is invalid.")]
    public static partial Error DatabaseQueryInvalid();

    /// <summary>The supplied data cannot be stored: a conversion, an overflow, a truncation or a missing
    /// required value.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("DATABASE_DATA_INVALID", ErrorType.Validation, "The supplied data is not valid for the database.")]
    public static partial Error DatabaseDataInvalid();

    /// <summary>The request is anonymous and needs an authenticated caller.</summary>
    /// <returns>An unauthorized error.</returns>
    [ErrorFactory("AUTH_REQUIRED", ErrorType.Unauthorized, "Authentication is required.")]
    public static partial Error AuthRequired();

    /// <summary>Request validation found one or more invalid fields.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("VALIDATION_ERROR", ErrorType.Validation, "One or more validation errors occurred.")]
    public static partial Error ValidationError();
}
