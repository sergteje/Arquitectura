using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Numerics;

public class LabRequestPricingTests
{
    [Fact]
    public void NullPricingRetainsLegacyAndExactPricingComputesAllAmounts()
    {
        Assert.Null(LabRequestPricingRules.Calculate(null,2).ShouldSucceed());
        var result=LabRequestPricingRules.Calculate(new("EUR",[new("1250","799"),new("500","1")]),2).ShouldSucceed()!;
        Assert.Equal("1000",result.TotalMinor);
        Assert.Equal("999",result.Lines[0].LineTotalMinor);
        Assert.Equal("1",result.Lines[1].LineTotalMinor);
        Assert.True(LabRequestPricingRules.IsProjection(result,2));
        Assert.False(LabRequestPricingRules.IsProjection(result with {TotalMinor="999"},2));
        Assert.False(LabRequestPricingRules.IsProjection(result with {Lines=[result.Lines[0] with {LineTotalMinor="998"},result.Lines[1]]},2));
    }

    [Theory]
    [InlineData("0","1")]
    [InlineData("-1","1")]
    [InlineData("1","-1")]
    public void DocumentSpecificRulesRejectNonpositiveQuantityOrNegativePrice(string quantity,string price) =>
        Assert.Equal("LAB_REQUEST_INVALID",LabRequestPricingRules.Calculate(new("EUR",[new(quantity,price)]),1).ShouldFail().Code);

    [Fact]
    public void InvalidPricingAndOverflowAreTypedFailures()
    {
        Assert.Equal("LAB_REQUEST_INVALID",LabRequestPricingRules.Calculate(new("EUR",[new("1","1")]),2).ShouldFail().Code);
        Assert.Equal("LAB_REQUEST_INVALID",LabRequestPricingRules.Calculate(new("EUR",[null]),1).ShouldFail().Code);
        Assert.Equal("SCALED_NUMBER_OVERFLOW",LabRequestPricingRules.Calculate(new("EUR",[new("1000","9223372036854775807"),new("1000","1")]),2).ShouldFail().Code);
    }
}
