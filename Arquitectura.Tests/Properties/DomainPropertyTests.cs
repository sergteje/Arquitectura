using System.Globalization;
using BuildingBlocks.Abstractions.Numerics;
using BuildingBlocks.Abstractions.Pagination;
using CsCheck;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Modules.Weather.Contracts;
using Modules.Weather.Features.Weather.Validators;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Properties;

public class DomainPropertyTests
{
    private static readonly string[] Currencies = ["EUR", "USD", "GBP", "JPY", "KWD"];

    [Fact]
    public void SignedMoneyMultiplicationMatchesIndependentDecimalOracle()
    {
        var generator = Gen.Select(Gen.Long, Gen.Long[-1_000_000, 1_000_000], Gen.Int[0, 4], Gen.Int[0, 4]);
        PropertyCorpus.Check(generator, 1, input =>
        {
            var (price, randomQuantity, quantityKind, currencyIndex) = input;
            var quantity = quantityKind switch { 0 => 500L, 1 => -500L, 2 => 0L, 3 => 1000L, _ => randomQuantity };
            var currency = Currency.FromCode(Currencies[currencyIndex]).ShouldSucceed();
            // The product stays below decimal.MaxValue, including full signed Int64 prices.
            var expected = decimal.Round((decimal)price * quantity / 1000m, 0, MidpointRounding.AwayFromZero);
            var result = Money.FromMinorUnits(price, currency).ShouldSucceed().Multiply(Quantity.FromMilliUnits(quantity));
            if (expected is < long.MinValue or > long.MaxValue)
                Assert.Equal("SCALED_NUMBER_OVERFLOW", result.ShouldFail().Code);
            else
            {
                var value = result.ShouldSucceed();
                Assert.Equal((long)expected, value.MinorUnits);
                Assert.Equal(currency, value.Currency);
                Assert.Equal(expected.ToString("0", CultureInfo.InvariantCulture), value.ToWireString());
            }
        });
    }

    [Fact]
    public void PricingPreservesPerLineRoundingAndPermutationTotals()
    {
        var lines = Gen.Select(Gen.Int[1, 100_000], Gen.Int[0, 1_000_000_000]).Array[1, 16];
        PropertyCorpus.Check(Gen.Select(lines, Gen.Int[0, 4]), 2, input =>
        {
            var (pairs, currencyIndex) = input;
            var currency = Currencies[currencyIndex];
            var expected = pairs.Select(pair => (long)decimal.Round((decimal)pair.Item1 * pair.Item2 / 1000m, 0, MidpointRounding.AwayFromZero)).ToArray();
            var source = pairs.Select(pair => (SaveLabRequestPrice?)new SaveLabRequestPrice(
                pair.Item1.ToString(CultureInfo.InvariantCulture), pair.Item2.ToString(CultureInfo.InvariantCulture))).ToList();
            var projection = LabRequestPricingRules.Calculate(new(currency, source), pairs.Length).ShouldSucceed()!;
            Assert.Equal(currency, projection.Currency);
            Assert.Equal(expected.Select(value => value.ToString(CultureInfo.InvariantCulture)), projection.Lines.Select(line => line.LineTotalMinor));
            Assert.Equal(expected.Sum().ToString(CultureInfo.InvariantCulture), projection.TotalMinor);
            Assert.True(LabRequestPricingRules.IsProjection(projection, pairs.Length));
            var reversed = LabRequestPricingRules.Calculate(new(currency, source.AsEnumerable().Reverse().ToList()), pairs.Length).ShouldSucceed()!;
            Assert.Equal(projection.TotalMinor, reversed.TotalMinor);
            Assert.Equal(expected.Reverse().Select(value => value.ToString(CultureInfo.InvariantCulture)), reversed.Lines.Select(line => line.LineTotalMinor));
            Assert.False(LabRequestPricingRules.IsProjection(projection with { TotalMinor = (expected.Sum() + 1).ToString(CultureInfo.InvariantCulture) }, pairs.Length));
        });
    }

    [Fact]
    public void PaginationMetadataMatchesIntegerDivisionAndWideOffsets()
    {
        var generator = Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[1, int.MaxValue], Gen.Int[1, int.MaxValue], Gen.Int[0, 5]);
        PropertyCorpus.Check(generator, 3, input =>
        {
            var (total, randomSize, randomPage, mode) = input;
            var size = mode switch { 0 => 1, 1 => 100, 2 => int.MaxValue, _ => randomSize };
            var pages = total / size + (total % size == 0 ? 0 : 1);
            var page = mode switch { 0 => 1, 1 => Math.Max(1, pages), 2 => int.MaxValue, 3 => Math.Max(1, pages - 1), _ => randomPage };
            var request = new PaginationRequest { Page = page, PageSize = size };
            Assert.Equal(((long)page - 1) * size, request.Skip);
            var response = PaginatedResponse<int>.Create([], page, size, total);
            var pageResult = new PaginatedResult<int> { Page = page, PageSize = size, TotalCount = total };
            Assert.Equal(pages, response.TotalPages);
            Assert.Equal(pages, pageResult.TotalPages);
            Assert.Equal(page < pages, response.HasNextPage);
            Assert.Equal(page < pages, pageResult.HasNextPage);
            Assert.Equal(page > 1, response.HasPreviousPage);
            Assert.Equal(page > 1, pageResult.HasPreviousPage);
        });
    }

    [Fact]
    public void WeatherVersionValidatorsAcceptExactHexAndRejectCorruptedTokens()
    {
        var generator = Gen.Select(Gen.Byte.Array[8], Gen.Int[0, 15]);
        var request = new CreateWeatherForecastRequest { Date = new DateOnly(2040, 2, 29), TemperatureC = 20, Summary = "Fixture" };
        var update = new UpdateWeatherForecastCommandValidator();
        var delete = new DeleteWeatherForecastCommandValidator();
        PropertyCorpus.Check(generator, 4, input =>
        {
            var (bytes, index) = input;
            var hex = Convert.ToHexString(bytes);
            foreach (var valid in new[] { hex, hex.ToLowerInvariant() })
            {
                Assert.True(update.TestValidate(new UpdateWeatherForecastCommand(42, request, valid)).IsValid);
                Assert.True(delete.TestValidate(new DeleteWeatherForecastCommand(42, valid)).IsValid);
            }
            var invalid = hex[..index] + "G" + hex[(index + 1)..];
            foreach (var candidate in new[] { invalid, hex[..15], hex + "0" })
            {
                update.TestValidate(new UpdateWeatherForecastCommand(42, request, candidate)).ShouldHaveValidationErrorFor(command => command.ExpectedVersion);
                delete.TestValidate(new DeleteWeatherForecastCommand(42, candidate)).ShouldHaveValidationErrorFor(command => command.ExpectedVersion);
            }
        });
    }
}

/// <summary>Fixed PCG corpus on success; CsCheck's bounded shrinking on failure, with the exact failing seed.</summary>
internal static class PropertyCorpus
{
    private const int Cases = 512;
    private const ulong BaseSeed = 0x478C5C4EUL;

    internal static void Check<T>(Gen<T> generator, uint stream, Action<T> assertion)
    {
        // Set only in a filtered single-property development replay, never in ordinary CI.
        var replay = Environment.GetEnvironmentVariable("ARQUITECTURA_CSCHECK_REPLAY_SEED");
        if (!string.IsNullOrWhiteSpace(replay))
        {
            generator.Sample(assertion, seed: replay, iter: 1, threads: 1, time: -2);
            return;
        }

        var pcg = new PCG(stream, BaseSeed);
        for (var index = 0; index < Cases; index++)
        {
            var seed = pcg.ToString();
            try
            {
                assertion(generator.Generate(pcg, null, out _));
            }
            catch (Exception)
            {
                // Sample replays the saved state first, then searches for smaller cases.
                // Its remaining samples are random; the reported minimal seed is replayable.
                generator.Sample(assertion, seed: seed, iter: Cases, threads: 1, time: -2);
                throw;
            }
        }
    }
}
