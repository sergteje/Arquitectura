using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Errors;

// These public error codes, categories and fixed client-safe messages form a compatibility contract.
public sealed class SharedErrorFactoryContractTests
{
    [Fact]
    public void CommonErrors_PreservesClientSafeContract()
    {
        Verify(CommonErrors.DatabaseError(), "DATABASE_ERROR", ErrorType.Unexpected,
            "The database operation failed.");
        Verify(CommonErrors.DatabaseProcedureMissing(), "DATABASE_PROCEDURE_MISSING", ErrorType.Unexpected,
            "A required database procedure is missing.");
        Verify(CommonErrors.DatabaseColumnMissing(), "DATABASE_COLUMN_MISSING", ErrorType.Unexpected,
            "A required database column is missing.");
        Verify(CommonErrors.DatabaseObjectMissing(), "DATABASE_OBJECT_MISSING", ErrorType.Unexpected,
            "A required database object is missing.");
        Verify(CommonErrors.DatabaseConstraintViolation(), "DATABASE_CONSTRAINT_VIOLATION", ErrorType.Conflict,
            "The operation conflicts with existing data.");
        Verify(CommonErrors.DatabaseUnavailable(), "DATABASE_UNAVAILABLE", ErrorType.Unexpected,
            "The database is unavailable.");
        Verify(CommonErrors.DatabaseTimeout(), "DATABASE_TIMEOUT", ErrorType.Timeout,
            "The database operation timed out.");
        Verify(CommonErrors.DatabaseDeadlock(), "DATABASE_DEADLOCK", ErrorType.Unexpected,
            "The database detected a deadlock and rolled back the operation.");
        Verify(CommonErrors.DatabasePermissionDenied(), "DATABASE_PERMISSION_DENIED", ErrorType.Unexpected,
            "The database rejected the operation because of insufficient permissions.");
        Verify(CommonErrors.DatabaseQueryInvalid(), "DATABASE_QUERY_INVALID", ErrorType.Unexpected,
            "A database statement required by this operation is invalid.");
        Verify(CommonErrors.DatabaseDataInvalid(), "DATABASE_DATA_INVALID", ErrorType.Validation,
            "The supplied data is not valid for the database.");
        Verify(CommonErrors.AuthRequired(), "AUTH_REQUIRED", ErrorType.Unauthorized,
            "Authentication is required.");
        Verify(CommonErrors.ValidationError(), "VALIDATION_ERROR", ErrorType.Validation,
            "One or more validation errors occurred.");
    }

    [Fact]
    public void DocumentFileErrors_PreservesClientSafeContract()
    {
        Verify(DocumentFileErrors.Invalid(), "DOCUMENT_INVALID", ErrorType.Validation,
            "The document filename, media type, content or size is invalid.");
        Verify(DocumentFileErrors.NotAvailable(), "DOCUMENT_NOT_AVAILABLE", ErrorType.NotFound,
            "The document is not available.");
        Verify(DocumentFileErrors.Conflict(), "DOCUMENT_STORAGE_CONFLICT", ErrorType.Conflict,
            "The document storage identifier is already in use.");
        Verify(DocumentFileErrors.StorageFailed(), "DOCUMENT_STORAGE_FAILED", ErrorType.Unexpected,
            "The document storage operation failed.");
    }

    [Fact]
    public void ImportErrors_PreservesClientSafeContract()
    {
        Verify(ImportErrors.InvalidInput(), "IMPORT_INPUT_INVALID", ErrorType.Validation,
            "The import stream or reader options are invalid.");
        Verify(ImportErrors.InvalidLimits(), "IMPORT_LIMITS_INVALID", ErrorType.Validation,
            "The import limits are outside permitted bounds.");
        Verify(ImportErrors.LimitExceeded(), "IMPORT_LIMIT_EXCEEDED", ErrorType.Validation,
            "The import exceeds a permitted resource limit.");
        Verify(ImportErrors.MalformedCsv(), "IMPORT_CSV_MALFORMED", ErrorType.Validation,
            "The CSV is not valid UTF-8 RFC4180 data.");
        Verify(ImportErrors.MalformedXlsx(), "IMPORT_XLSX_MALFORMED", ErrorType.Validation,
            "The XLSX package or cell data is malformed.");
        Verify(ImportErrors.UnsupportedXlsx(), "IMPORT_XLSX_UNSUPPORTED", ErrorType.Validation,
            "Only standard data-only XLSX packages with internal relationships are supported.");
        Verify(ImportErrors.Formula(), "IMPORT_XLSX_FORMULA", ErrorType.Validation,
            "The XLSX contains an unsupported formula.");
        Verify(ImportErrors.CellError(), "IMPORT_XLSX_CELL_ERROR", ErrorType.Validation,
            "The XLSX contains an error cell.");
    }

    [Fact]
    public void PdfReportErrors_PreservesClientSafeContract()
    {
        Verify(PdfReportErrors.InvalidReport(), "PDF_REPORT_INVALID", ErrorType.Validation,
            "The PDF report or its text is invalid.");
        Verify(PdfReportErrors.LimitExceeded(), "PDF_REPORT_LIMIT_EXCEEDED", ErrorType.Validation,
            "The PDF report exceeds its allowed size or row limit.");
        Verify(PdfReportErrors.InvalidValue(), "PDF_REPORT_VALUE_INVALID", ErrorType.Validation,
            "A PDF report value is out of range or has more than two decimal places.");
        Verify(PdfReportErrors.InvalidDestination(), "PDF_DESTINATION_INVALID", ErrorType.Validation,
            "A writable PDF destination is required.");
        Verify(PdfReportErrors.WriteFailed(), "PDF_WRITE_FAILED", ErrorType.Unexpected,
            "The PDF could not be written.");
    }

    [Fact]
    public void ScaledNumberErrors_PreservesClientSafeContract()
    {
        Verify(ScaledNumberErrors.InvalidInteger(), "SCALED_INTEGER_INVALID", ErrorType.Validation,
            "The scaled integer must be a canonical signed Int64 string.");
        Verify(ScaledNumberErrors.UnsupportedCurrency(), "CURRENCY_UNSUPPORTED", ErrorType.Validation,
            "The currency code is not supported.");
        Verify(ScaledNumberErrors.CurrencyMismatch(), "CURRENCY_MISMATCH", ErrorType.Validation,
            "Amounts must use the same currency.");
        Verify(ScaledNumberErrors.Overflow(), "SCALED_NUMBER_OVERFLOW", ErrorType.Validation,
            "The scaled number exceeds its supported range.");
    }

    private static void Verify(Error error, string code, ErrorType type, string message)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(type, error.Type);
        Assert.Equal(message, error.Message);
    }
}
