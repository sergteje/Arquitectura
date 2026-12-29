using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
using FluentAssertions;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class DurableJobTraceTests
{
    [Fact]
    public void CaptureUsesLocalServerSpanNotRemoteParentChildOrBaggage()
    {
        using var source=new ActivitySource("fixture-server-trace");
        using var listener=new ActivityListener
        {
            ShouldListenTo=candidate=>candidate.Name==source.Name,
            Sample=(ref ActivityCreationOptions<ActivityContext> _)=>ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        const string parent="00-1234567890abcdef1234567890abcdef-1234567890abcdef-01";
        ActivityContext.TryParse(parent,"fixture=do-not-persist",true,out var remote).Should().BeTrue();
        using var server=source.StartActivity("http",ActivityKind.Server,remote)!;
        server.AddBaggage("fixture","do-not-persist");
        using var child=source.StartActivity("mediator",ActivityKind.Internal)!;
        DurableJobTrace.CaptureServerTraceParent().Should().Be(server.Id).And.NotBe(parent).And.NotBe(child.Id);
        DurableJobTrace.CaptureServerTraceParent()!.Length.Should().Be(55);
    }

    [Theory]
    [InlineData("null", null)]
    [InlineData("empty", "")]
    [InlineData("zero-trace", "00-00000000000000000000000000000000-1234567890abcdef-01")]
    [InlineData("zero-span", "00-1234567890abcdef1234567890abcdef-0000000000000000-01")]
    [InlineData("uppercase", "00-1234567890abcdef1234567890abcdef-1234567890abcdeF-01")]
    [InlineData("whitespace", "00-1234567890abcdef1234567890abcdef-1234567890abcdef-0 ")]
    [InlineData("extra", "00-1234567890abcdef1234567890abcdef-1234567890abcdef-01-extra")]
    [InlineData("version", "01-1234567890abcdef1234567890abcdef-1234567890abcdef-01")]
    public void InvalidOrLegacyOriginsCannotBecomeLinks(string label, string? origin)
    {
        DurableJobTrace.TryRead(origin,out _).Should().BeFalse("invalid origin case {0}", label);
    }
}
