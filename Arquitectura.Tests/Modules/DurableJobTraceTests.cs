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

    [Fact]
    public void ValidOriginCreatesIndependentConsumerWithOnlyW3CLink()
    {
        const string origin = "00-1234567890abcdef1234567890abcdef-1234567890abcdef-01";
        Assert.True(DurableJobTrace.TryRead(origin, out var context));
        Assert.Equal("1234567890abcdef1234567890abcdef", context.TraceId.ToString());
        Assert.Equal("1234567890abcdef", context.SpanId.ToString());
        Assert.Equal(ActivityTraceFlags.Recorded, context.TraceFlags);
        Assert.True(context.IsRemote);
        Assert.Null(context.TraceState);

        using var listener = ConsumerListener();
        ActivitySource.AddActivityListener(listener);
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var attempt = DurableJobTrace.StartConsumer("fixture.consume", origin);
            Assert.NotNull(attempt);
            Assert.Equal(ActivityKind.Consumer, attempt.Kind);
            Assert.Equal(default, attempt.ParentSpanId);
            Assert.NotEqual(context.TraceId, attempt.TraceId);
            var link = Assert.Single(attempt.Links);
            Assert.Equal(context, link.Context);
            Assert.Empty(attempt.Baggage);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public void UntrustedOriginStartsConsumerWithoutLink()
    {
        using var listener = ConsumerListener();
        ActivitySource.AddActivityListener(listener);
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using var attempt = DurableJobTrace.StartConsumer("fixture.consume", "invalid");
            Assert.NotNull(attempt);
            Assert.Equal(ActivityKind.Consumer, attempt.Kind);
            Assert.Equal(default, attempt.ParentSpanId);
            Assert.Empty(attempt.Links);
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public void NoServerContextCannotBecomeDurableOrigin()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            Assert.Null(DurableJobTrace.CaptureServerTraceParent());
            using var ambient = new Activity("fixture-internal").SetIdFormat(ActivityIdFormat.W3C).Start();
            Assert.Null(DurableJobTrace.CaptureServerTraceParent());
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    [Fact]
    public void HierarchicalServerContextIsNotPersisted()
    {
        using var source = new ActivitySource("fixture-hierarchical");
        using var listener = new ActivityListener
        {
            ShouldListenTo = candidate => candidate.Name == source.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        using var parent = new Activity("fixture-parent").SetIdFormat(ActivityIdFormat.Hierarchical).Start();
        using var server = source.CreateActivity("server", ActivityKind.Server, parent.Id!);
        Assert.NotNull(server);
        server.SetIdFormat(ActivityIdFormat.Hierarchical).Start();
        Assert.Equal(ActivityIdFormat.Hierarchical, server.IdFormat);
        Assert.Null(DurableJobTrace.CaptureServerTraceParent());
    }

    private static ActivityListener ConsumerListener() => new()
    {
        ShouldListenTo = candidate => candidate.Name == DurableJobTrace.SourceName,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
    };
}
