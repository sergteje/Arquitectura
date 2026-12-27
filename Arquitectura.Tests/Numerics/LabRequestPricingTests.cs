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

    [Fact]
    public void MaximumLinesAndZeroUnitPriceAreValidButExcessLinesFail()
    {
        var lines=Enumerable.Range(1,LabRequestRules.MaximumLines)
            .Select(_=>(SaveLabRequestPrice?)new SaveLabRequestPrice("1000","0")).ToList();
        var pricing=new SaveLabRequestPricing("EUR",lines);
        var calculated=LabRequestPricingRules.Calculate(pricing,LabRequestRules.MaximumLines).ShouldSucceed()!;
        Assert.Equal("0",calculated.TotalMinor);
        Assert.Equal(LabRequestRules.MaximumLines,calculated.Lines.Count);
        Assert.All(calculated.Lines,line=>Assert.Equal("0",line.LineTotalMinor));
        Assert.True(LabRequestPricingRules.IsProjection(calculated,LabRequestRules.MaximumLines));

        var excess=pricing with {Lines=[..lines,new("1000","0")]};
        Assert.Equal("LAB_REQUEST_INVALID",LabRequestPricingRules.Calculate(excess,LabRequestRules.MaximumLines+1).ShouldFail().Code);
        Assert.Equal("LAB_REQUEST_INVALID",LabRequestPricingRules.Calculate(pricing with {Lines=[]},0).ShouldFail().Code);
    }

    [Fact]
    public void CorruptPricingProjectionCannotEscapeAsSuccessOrThrow()
    {
        var calculated=LabRequestPricingRules.Calculate(new("EUR",[new("1000","1"),new("1000","2")]),2).ShouldSucceed()!;
        Assert.False(LabRequestPricingRules.IsProjection(calculated with {Lines=null!},2));
        Assert.False(LabRequestPricingRules.IsProjection(calculated with {Lines=[calculated.Lines[0],null!]},2));
        Assert.False(LabRequestPricingRules.IsProjection(calculated with {Currency="INVALID"},2));
        Assert.False(LabRequestPricingRules.IsProjection(calculated with {Lines=[calculated.Lines[0] with {QuantityMilli="0"},calculated.Lines[1]]},2));
        Assert.False(LabRequestPricingRules.IsProjection(calculated,1));
    }
}
