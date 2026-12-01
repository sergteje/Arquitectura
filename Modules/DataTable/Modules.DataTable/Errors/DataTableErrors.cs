using ResulTus;

namespace Modules.DataTable.Errors;

/// <summary>Errors owned by the DataTable module.</summary>
/// <remarks>
/// The persistence failures carry a fixed message: the exception behind them is logged by the
/// repository, and the SQL classification may replace the code with a more specific one.
/// </remarks>
[ResultErrors]
public static partial class DataTableErrors
{
    /// <summary>No table matches the key.</summary>
    /// <param name="tableKey">The table key that was searched.</param>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("TABLE_NOT_FOUND", ErrorType.NotFound, "Table '{tableKey}' not found")]
    public static partial Error TableNotFound(string tableKey);

    /// <summary>Reading the table configuration failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("CONFIG_ERROR", ErrorType.Failure, "The table configuration could not be read.")]
    public static partial Error ConfigError();

    /// <summary>Saving the user configuration failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("SAVE_CONFIG_ERROR", ErrorType.Failure, "Saving the table configuration failed.")]
    public static partial Error SaveConfigError();

    /// <summary>Resetting the user configuration failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("RESET_CONFIG_ERROR", ErrorType.Failure, "Resetting the table configuration failed.")]
    public static partial Error ResetConfigError();

    /// <summary>Reading table data failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("DATA_ERROR", ErrorType.Failure, "Reading the table data failed.")]
    public static partial Error DataError();

    /// <summary>Creating the export request failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("EXPORT_ERROR", ErrorType.Failure, "Creating the export failed.")]
    public static partial Error ExportError();
}
