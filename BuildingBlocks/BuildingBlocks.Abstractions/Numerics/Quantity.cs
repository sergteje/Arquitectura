using System.Numerics;
using ResulTus;
using ResulTus.Extensions;

namespace BuildingBlocks.Abstractions.Numerics;

/// <summary>Quantity at fixed scale three; zero (including the CLR default) is valid.</summary>
public readonly record struct Quantity
{
    public const int Scale = 3;
    internal const int UnitsPerWhole = 1000;

    private Quantity(long milliUnits) => MilliUnits = milliUnits;

    public long MilliUnits { get; }

    public static Quantity FromMilliUnits(long value) => new(value);
    public static Result<Quantity> Parse(string? text) => ScaledInteger.Parse(text).Map(value => FromMilliUnits(value));
    public string ToWireString() => ScaledInteger.Format(MilliUnits);

    public Result<Quantity> Add(Quantity other) =>
        ScaledInteger.Narrow((BigInteger)MilliUnits + other.MilliUnits).Map(FromMilliUnits);
}
