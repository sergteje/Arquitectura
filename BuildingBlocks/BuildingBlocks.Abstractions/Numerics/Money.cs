using System.Numerics;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using ResulTus.Extensions;

namespace BuildingBlocks.Abstractions.Numerics;

/// <summary>Signed minor currency units, with explicit currency identity and no implicit floating-point conversions.</summary>
public sealed record Money
{
    private Money(long minorUnits, Currency currency) => (MinorUnits, Currency) = (minorUnits, currency);

    public long MinorUnits { get; }
    public Currency Currency { get; }

    public static Result<Money> FromMinorUnits(long minorUnits, Currency? currency) =>
        currency is not null
            ? Result<Money>.Success(new(minorUnits, currency))
            : Result<Money>.Failure(ScaledNumberErrors.UnsupportedCurrency());

    public static Result<Money> Parse(string? text, string? currencyCode) =>
        Currency.FromCode(currencyCode)
            .Bind(currency => ScaledInteger.Parse(text).Map(value => new Money(value, currency)));

    public string ToWireString() => ScaledInteger.Format(MinorUnits);

    public Result<Money> Add(Money other) =>
        Result<Money>.Success(other)
            .Ensure(value => value.Currency == Currency, () => ScaledNumberErrors.CurrencyMismatch())
            .Bind(value => ScaledInteger.Narrow((BigInteger)MinorUnits + value.MinorUnits))
            .Map(value => new Money(value, Currency));

    /// <summary>Multiply a unit price by a fixed-scale quantity; round each line midpoint away from zero.</summary>
    public Result<Money> Multiply(Quantity quantity) =>
        ScaledInteger.Narrow(ScaledInteger.RoundToMinorUnit(
            (BigInteger)MinorUnits * quantity.MilliUnits, Quantity.UnitsPerWhole))
            .Map(value => new Money(value, Currency));
}
