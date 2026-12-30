using ResulTus;

namespace BuildingBlocks.Abstractions.Errors;

/// <summary>Stable, client-safe errors for sequential file import. Parser details are not exposed.</summary>
[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class ImportErrors
{
    [ErrorFactory("IMPORT_INPUT_INVALID", ErrorType.Validation, "The import stream or reader options are invalid.")]
    public static partial Error InvalidInput();

    [ErrorFactory("IMPORT_LIMITS_INVALID", ErrorType.Validation, "The import limits are outside permitted bounds.")]
    public static partial Error InvalidLimits();

    [ErrorFactory("IMPORT_LIMIT_EXCEEDED", ErrorType.Validation, "The import exceeds a permitted resource limit.")]
    public static partial Error LimitExceeded();

    [ErrorFactory("IMPORT_CSV_MALFORMED", ErrorType.Validation, "The CSV is not valid UTF-8 RFC4180 data.")]
    public static partial Error MalformedCsv();

    [ErrorFactory("IMPORT_XLSX_MALFORMED", ErrorType.Validation, "The XLSX package or cell data is malformed.")]
    public static partial Error MalformedXlsx();

    [ErrorFactory("IMPORT_XLSX_UNSUPPORTED", ErrorType.Validation, "Only standard data-only XLSX packages with internal relationships are supported.")]
    public static partial Error UnsupportedXlsx();

    [ErrorFactory("IMPORT_XLSX_FORMULA", ErrorType.Validation, "The XLSX contains an unsupported formula.")]
    public static partial Error Formula();

    [ErrorFactory("IMPORT_XLSX_CELL_ERROR", ErrorType.Validation, "The XLSX contains an error cell.")]
    public static partial Error CellError();
}
