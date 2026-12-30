using ResulTus;

namespace Modules.DataTable.Errors;

/// <summary>Errors owned by the DataTable module.</summary>
/// <remarks>
/// The persistence failures carry a fixed message: the exception behind them is logged by the
/// repository, and the SQL classification may replace the code with a more specific one.
/// </remarks>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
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

    /// <summary>The selected grouped page contains too many descendant rows.</summary>
    [ErrorFactory("GRID_GROUP_LIMIT_EXCEEDED", ErrorType.Validation, "The grouped result is too large. Narrow the filters or reduce the page size.")]
    public static partial Error GroupLimitExceeded();

    /// <summary>Creating the export request failed.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("EXPORT_ERROR", ErrorType.Failure, "Creating the export failed.")]
    public static partial Error ExportError();

    /// <summary>A sort column is not allowed.</summary>
    /// <param name="column">The column identifier.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_SORT_COLUMN", ErrorType.Validation, "Sort column '{column}' is not allowed.")]
    public static partial Error InvalidSortColumn(string column);

    /// <summary>A filter column is not allowed.</summary>
    /// <param name="column">The column identifier.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_FILTER_COLUMN", ErrorType.Validation, "Filter column '{column}' is not allowed.")]
    public static partial Error InvalidFilterColumn(string column);

    /// <summary>A filter operator is not allowed for the column.</summary>
    /// <param name="column">The column identifier.</param>
    /// <param name="operatorId">The operator identifier.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_FILTER_OPERATOR", ErrorType.Validation, "Filter operator '{operatorId}' is not allowed for column '{column}'.")]
    public static partial Error InvalidFilterOperator(string column, string operatorId);

    /// <summary>A filter value is invalid for the column.</summary>
    /// <param name="column">The column identifier.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_FILTER_VALUE", ErrorType.Validation, "The filter value for column '{column}' is invalid.")]
    public static partial Error InvalidFilterValue(string column);

    /// <summary>The table request is structurally invalid.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_TABLE_REQUEST", ErrorType.Validation, "The table request is invalid.")]
    public static partial Error InvalidTableRequest();

    /// <summary>The requested page size exceeds the definition limit.</summary>
    /// <param name="maxPageSize">The maximum allowed page size.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("PAGE_SIZE_OUT_OF_RANGE", ErrorType.Validation, "PageSize must be between 1 and {maxPageSize}.")]
    public static partial Error PageSizeOutOfRange(int maxPageSize);

    /// <summary>The preferences payload is invalid.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_PREFERENCES", ErrorType.Validation, "The preferences are invalid.")]
    public static partial Error InvalidPreferences();

    /// <summary>The preferences were modified concurrently.</summary>
    /// <param name="currentRevision">The current stored revision.</param>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("PREFERENCES_CONFLICT", ErrorType.Conflict, "Preferences were modified concurrently. Current revision: {currentRevision}.")]
    public static partial Error PreferencesConflict(int currentRevision);

    /// <summary>The requested view does not exist for the user and table.</summary>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("VIEW_NOT_FOUND", ErrorType.NotFound, "View not found.")]
    public static partial Error ViewNotFound();

    /// <summary>A group column is not allowed.</summary>
    /// <param name="column">The column identifier.</param>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_GROUP_COLUMN", ErrorType.Validation, "Group column '{column}' is not allowed.")]
    public static partial Error InvalidGroupColumn(string column);

    /// <summary>A view with the same name already exists for the user and table.</summary>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("VIEW_NAME_CONFLICT", ErrorType.Conflict, "A view with that name already exists for this table.")]
    public static partial Error ViewNameConflict();

    /// <summary>The view configuration is invalid.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("INVALID_VIEW_CONFIGURATION", ErrorType.Validation, "The view configuration is invalid.")]
    public static partial Error InvalidViewConfiguration();

    /// <summary>Export is not enabled for the table.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("EXPORT_NOT_SUPPORTED", ErrorType.Validation, "Export is not enabled for this table.")]
    public static partial Error ExportNotSupported();

    /// <summary>The requested export does not exist for the user.</summary>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("EXPORT_NOT_FOUND", ErrorType.NotFound, "Export request not found.")]
    public static partial Error ExportNotFound();

    /// <summary>The export request is not completed yet.</summary>
    /// <returns>A conflict error.</returns>
    [ErrorFactory("EXPORT_NOT_READY", ErrorType.Conflict, "The export is not ready yet.")]
    public static partial Error ExportNotReady();

    /// <summary>The table definition needed by an export job no longer exists.</summary>
    /// <returns>A not-found error.</returns>
    [ErrorFactory("EXPORT_DEFINITION_NOT_FOUND", ErrorType.NotFound, "Table definition not found.")]
    public static partial Error ExportDefinitionNotFound();

    /// <summary>The stored export request payload is invalid.</summary>
    /// <returns>A validation error.</returns>
    [ErrorFactory("EXPORT_REQUEST_INVALID", ErrorType.Validation, "The export request is invalid.")]
    public static partial Error ExportRequestInvalid();

    /// <summary>Reading the pages of the grid provider failed during an export job.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("EXPORT_DATA_READ_FAILED", ErrorType.Failure, "Reading the export data failed.")]
    public static partial Error ExportDataReadFailed();

    /// <summary>The export request quota has been reached.</summary>
    [ErrorFactory("EXPORT_QUOTA_EXCEEDED", ErrorType.Conflict, "The export request quota has been reached. Try again later.")]
    public static partial Error ExportQuotaExceeded();

    /// <summary>The export exceeds its resource budget.</summary>
    [ErrorFactory("EXPORT_LIMIT_EXCEEDED", ErrorType.Failure, "The export exceeds the row or file-size limit.")]
    public static partial Error ExportLimitExceeded();

    /// <summary>The export execution deadline has elapsed.</summary>
    [ErrorFactory("EXPORT_TIMEOUT", ErrorType.Failure, "The export execution deadline elapsed.")]
    public static partial Error ExportTimeout();

    /// <summary>An export job failed unexpectedly.</summary>
    /// <returns>A failure error.</returns>
    [ErrorFactory("EXPORT_FAILED", ErrorType.Failure, "Export failed.")]
    public static partial Error ExportFailed();
}
