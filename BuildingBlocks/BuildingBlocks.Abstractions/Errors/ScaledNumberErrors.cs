using ResulTus;

namespace BuildingBlocks.Abstractions.Errors;

[ResultErrors, global::ResulTus.SourceGenerators.GenerateErrorCatalog]
public static partial class ScaledNumberErrors
{
    [ErrorFactory("SCALED_INTEGER_INVALID", ErrorType.Validation, "The scaled integer must be a canonical signed Int64 string.")]
    public static partial Error InvalidInteger();

    [ErrorFactory("CURRENCY_UNSUPPORTED", ErrorType.Validation, "The currency code is not supported.")]
    public static partial Error UnsupportedCurrency();

    [ErrorFactory("CURRENCY_MISMATCH", ErrorType.Validation, "Amounts must use the same currency.")]
    public static partial Error CurrencyMismatch();

    [ErrorFactory("SCALED_NUMBER_OVERFLOW", ErrorType.Validation, "The scaled number exceeds its supported range.")]
    public static partial Error Overflow();
}
