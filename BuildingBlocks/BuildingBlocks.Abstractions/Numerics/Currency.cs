using BuildingBlocks.Abstractions.Errors;
using ResulTus;

namespace BuildingBlocks.Abstractions.Numerics;

/// <summary>Supported currency identity and verified decimal scale; the laboratory intentionally uses a small catalogue.</summary>
public sealed record Currency
{
    private Currency(string code, int scale) => (Code, Scale) = (code, scale);

    public string Code { get; }
    public int Scale { get; }

    public static Result<Currency> FromCode(string? code) => code switch
    {
        "EUR" => Result<Currency>.Success(new("EUR", 2)),
        "USD" => Result<Currency>.Success(new("USD", 2)),
        "GBP" => Result<Currency>.Success(new("GBP", 2)),
        "JPY" => Result<Currency>.Success(new("JPY", 0)),
        "KWD" => Result<Currency>.Success(new("KWD", 3)),
        _ => Result<Currency>.Failure(ScaledNumberErrors.UnsupportedCurrency())
    };
}
