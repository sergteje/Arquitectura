using BuildingBlocks.Abstractions.Numerics;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Features;

/// <summary>Optional pricing of neutral request lines; quantities positive, unit prices nonnegative.</summary>
public static class LabRequestPricingRules
{
    public static Result<LabRequestPricingDto?> Calculate(SaveLabRequestPricing? pricing, int lineCount)
    {
        if (pricing is null)
            return Result<LabRequestPricingDto?>.Success(null);
        return Result<SaveLabRequestPricing>.Success(pricing)
            .Ensure(value => value.Lines is { Count: >= 1 and <= LabRequestRules.MaximumLines } &&
                value.Lines.Count == lineCount, () => LabRequestErrors.Invalid())
            .Bind(value => Currency.FromCode(value.Currency).Bind(currency => CalculateLines(currency, value.Lines!)))
            .Map(dto => (LabRequestPricingDto?)dto);
    }

    private static Result<LabRequestPricingDto> CalculateLines(Currency currency, List<SaveLabRequestPrice?> lines)
    {
        var total = Money.FromMinorUnits(0, currency);
        var calculated = new List<LabRequestPriceDto>(lines.Count);
        foreach (var line in lines)
        {
            if (line is null)
                return Result<LabRequestPricingDto>.Failure(LabRequestErrors.Invalid());
            var price = Quantity.Parse(line.QuantityMilli)
                .Ensure(quantity => quantity.MilliUnits > 0, () => LabRequestErrors.Invalid())
                .Bind(quantity => Money.Parse(line.UnitPriceMinor, currency.Code)
                    .Ensure(amount => amount.MinorUnits >= 0, () => LabRequestErrors.Invalid())
                    .Bind(amount => amount.Multiply(quantity).Map(value => new LabRequestPriceDto(
                        quantity.ToWireString(), amount.ToWireString(), value.ToWireString()))));
            if (!price.TryGetValue(out var entry, out var error) || entry is null)
                return Result<LabRequestPricingDto>.Failure(price.IsFailure ? error : LabRequestErrors.Invalid());
            calculated.Add(entry);
            total = total.Bind(previous => Money.Parse(entry.LineTotalMinor, currency.Code).Bind(previous.Add));
            if (total.TryGetError(out var totalError))
                return Result<LabRequestPricingDto>.Failure(totalError);
        }
        return total.Map(value => new LabRequestPricingDto(currency.Code, value.ToWireString(), calculated));
    }

    public static bool IsProjection(LabRequestPricingDto? pricing, int lineCount)
    {
        if (pricing is null) return true;
        if (pricing.Lines is null || pricing.Lines.Any(line => line is null)) return false;
        var body = new SaveLabRequestPricing(pricing.Currency,
            pricing.Lines.Select(line => (SaveLabRequestPrice?)new SaveLabRequestPrice(line.QuantityMilli, line.UnitPriceMinor)).ToList());
        var calculated = Calculate(body, lineCount);
        return calculated.TryGetValue(out var expected) && expected is not null &&
            expected.Currency == pricing.Currency && expected.TotalMinor == pricing.TotalMinor &&
            expected.Lines.SequenceEqual(pricing.Lines);
    }
}
