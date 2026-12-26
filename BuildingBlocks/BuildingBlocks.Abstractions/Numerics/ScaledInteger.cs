using System.Globalization;
using System.Numerics;
using BuildingBlocks.Abstractions.Errors;
using ResulTus;
using ResulTus.Extensions;

namespace BuildingBlocks.Abstractions.Numerics;

/// <summary>Exact signed Int64 wire and storage representation, independent of the current culture.</summary>
public static class ScaledInteger
{
    public static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static Result<long> Parse(string? text) =>
        text is { Length: > 0 and <= 20 } &&
        long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) &&
        string.Equals(text, Format(value), StringComparison.Ordinal)
            ? Result<long>.Success(value)
            : Result<long>.Failure(ScaledNumberErrors.InvalidInteger());

    internal static Result<long> Narrow(BigInteger value) =>
        Result<BigInteger>.Success(value)
            .Ensure(v => v >= long.MinValue && v <= long.MaxValue, () => ScaledNumberErrors.Overflow())
            .Map(v => (long)v);

    // Divide exactly using integer arithmetic, with explicit midpoint away from zero.
    internal static BigInteger RoundToMinorUnit(BigInteger numerator, int denominator)
    {
        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        return BigInteger.Abs(remainder) * 2 >= denominator
            ? quotient + numerator.Sign
            : quotient;
    }
}
