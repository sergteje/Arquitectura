using System.Globalization;
using BuildingBlocks.Abstractions.Numerics;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Numerics;

public class ScaledNumberTests
{
    [Theory]
    [InlineData("0", 0L)]
    [InlineData("1", 1L)]
    [InlineData("-1", -1L)]
    [InlineData("9007199254740993", 9007199254740993L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    public void WireIntegerRoundTripsExactly(string text, long expected)
    {
        Assert.Equal(expected, ScaledInteger.Parse(text).ShouldSucceed());
        Assert.Equal(text, ScaledInteger.Format(expected));
        Assert.Equal(text, Quantity.Parse(text).ShouldSucceed().ToWireString());
        Assert.Equal(text, Money.Parse(text, "EUR").ShouldSucceed().ToWireString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00")]
    [InlineData("-0")]
    [InlineData("+1")]
    [InlineData("01")]
    [InlineData("-01")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("1,0")]
    [InlineData("1.0")]
    [InlineData("1e3")]
    [InlineData("١")]
    [InlineData("1\0")]
    [InlineData("9223372036854775808")]
    [InlineData("-9223372036854775809")]
    public void InvalidIntegerReturnsTypedFailure(string? text)
    {
        Assert.Equal("SCALED_INTEGER_INVALID", ScaledInteger.Parse(text).ShouldFail().Code);
        Assert.Equal("SCALED_INTEGER_INVALID", Quantity.Parse(text).ShouldFail().Code);
        Assert.Equal("SCALED_INTEGER_INVALID", Money.Parse(text, "EUR").ShouldFail().Code);
    }

    [Theory]
    [InlineData("EUR", 2)]
    [InlineData("USD", 2)]
    [InlineData("GBP", 2)]
    [InlineData("JPY", 0)]
    [InlineData("KWD", 3)]
    public void CurrencyCatalogueHasExplicitScale(string code, int scale)
    {
        var currency = Currency.FromCode(code).ShouldSucceed();
        Assert.Equal(code, currency.Code);
        Assert.Equal(scale, currency.Scale);
        Assert.Equal(currency, Money.FromMinorUnits(100, currency).ShouldSucceed().Currency);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("eur")]
    [InlineData("EUR ")]
    [InlineData("XXX")]
    public void InvalidCurrencyFails(string? code)
    {
        Assert.Equal("CURRENCY_UNSUPPORTED", Currency.FromCode(code).ShouldFail().Code);
        Assert.Equal("CURRENCY_UNSUPPORTED", Money.Parse("1", code).ShouldFail().Code);
        Assert.Equal("CURRENCY_UNSUPPORTED", Money.FromMinorUnits(1, null).ShouldFail().Code);
    }

    [Theory]
    [InlineData(1L, 500L, 1L)]
    [InlineData(-1L, 500L, -1L)]
    [InlineData(1L, -500L, -1L)]
    [InlineData(-1L, -500L, 1L)]
    [InlineData(1L, 499L, 0L)]
    [InlineData(-1L, 499L, 0L)]
    [InlineData(7L, 1250L, 9L)]
    [InlineData(102L, 1500L, 153L)]
    [InlineData(long.MaxValue, 1000L, long.MaxValue)]
    [InlineData(long.MinValue, 1000L, long.MinValue)]
    [InlineData(long.MinValue, 0L, 0L)]
    public void MultiplyUsesExactIntermediateAndRoundsMidpointsAwayFromZero(long price, long quantity, long expected)
    {
        var currency = Currency.FromCode("EUR").ShouldSucceed();
        var amount = Money.FromMinorUnits(price, currency).ShouldSucceed()
            .Multiply(Quantity.FromMilliUnits(quantity)).ShouldSucceed();
        Assert.Equal(expected, amount.MinorUnits);
        Assert.Equal(currency, amount.Currency);
    }

    [Fact]
    public void QuantityAndMoneyOverflowAreFailures()
    {
        Assert.Equal(0L, default(Quantity).MilliUnits);
        var maxQuantity = Quantity.FromMilliUnits(long.MaxValue);
        var minQuantity = Quantity.FromMilliUnits(long.MinValue);
        Assert.Equal("SCALED_NUMBER_OVERFLOW", maxQuantity.Add(Quantity.FromMilliUnits(1)).ShouldFail().Code);
        Assert.Equal("SCALED_NUMBER_OVERFLOW", minQuantity.Add(Quantity.FromMilliUnits(-1)).ShouldFail().Code);
        Assert.Equal(-1L, maxQuantity.Add(minQuantity).ShouldSucceed().MilliUnits);

        var maxMoney = Money.Parse("9223372036854775807", "EUR").ShouldSucceed();
        var minMoney = Money.Parse("-9223372036854775808", "EUR").ShouldSucceed();
        Assert.Equal("SCALED_NUMBER_OVERFLOW", maxMoney.Add(Money.Parse("1", "EUR").ShouldSucceed()).ShouldFail().Code);
        Assert.Equal("SCALED_NUMBER_OVERFLOW", minMoney.Add(Money.Parse("-1", "EUR").ShouldSucceed()).ShouldFail().Code);
        Assert.Equal(-1L, maxMoney.Add(minMoney).ShouldSucceed().MinorUnits);
        Assert.Equal("SCALED_NUMBER_OVERFLOW", maxMoney.Multiply(maxQuantity).ShouldFail().Code);
        Assert.Equal("SCALED_NUMBER_OVERFLOW", minMoney.Multiply(Quantity.FromMilliUnits(-1000)).ShouldFail().Code);
    }

    [Theory]
    [InlineData("es-ES")]
    [InlineData("en-US")]
    [InlineData("ar-SA")]
    public void WireContractIsCultureInvariant(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal("-1234567", ScaledInteger.Format(-1234567));
            Assert.Equal(-1234567L, ScaledInteger.Parse("-1234567").ShouldSucceed());
            Assert.Equal("SCALED_INTEGER_INVALID", ScaledInteger.Parse("1,234").ShouldFail().Code);
            Assert.Equal("SCALED_INTEGER_INVALID", ScaledInteger.Parse("1.234").ShouldFail().Code);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void DifferentCurrencyCannotBeSummedEvenAtSameScale()
    {
        Assert.Equal("CURRENCY_MISMATCH", Money.Parse("0", "EUR").ShouldSucceed()
            .Add(Money.Parse("0", "USD").ShouldSucceed()).ShouldFail().Code);
    }

    [Fact]
    public void LaboratoryLineTotalsSumRoundedAmountsRatherThanRoundingGrandTotal()
    {
        var price = Money.Parse("1", "EUR").ShouldSucceed();
        var half = Quantity.Parse("500").ShouldSucceed();
        var first = price.Multiply(half).ShouldSucceed();
        var second = price.Multiply(half).ShouldSucceed();
        Assert.Equal(2L, first.Add(second).ShouldSucceed().MinorUnits);
        Assert.Equal(1L, price.Multiply(half.Add(half).ShouldSucceed()).ShouldSucceed().MinorUnits);
    }
}
