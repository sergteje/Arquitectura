using System.Diagnostics;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using FluentAssertions;
using ResulTus;
using ResulTus.Diagnostics;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public class DiagnosticsBehaviorTests
{
    private sealed record DiagnosticProbeRequest : IRequest<string>;

    private static ActivityListener Listen(List<Activity> activities) =>
        new()
        {
            ShouldListenTo = source => source.Name == ResultDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activities.Add
        };

    [Fact]
    public async Task Handle_Success_PublishesMediatorSpanWithRequestTag()
    {
        var activities = new List<Activity>();
        using var listener = Listen(activities);
        ActivitySource.AddActivityListener(listener);
        var behavior = new DiagnosticsBehavior<DiagnosticProbeRequest, string>();

        var result = await behavior.Handle(
            new DiagnosticProbeRequest(),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed().Should().Be("ok");
        var activity = activities.Should()
            .ContainSingle(candidate => candidate.DisplayName == "mediator DiagnosticProbeRequest")
            .Subject;
        activity.GetTagItem("mediator.request").Should().Be(nameof(DiagnosticProbeRequest));
        activity.GetTagItem("resul_tus.success").Should().Be(true);
    }

    [Fact]
    public async Task Handle_Failure_PublishesErrorTags()
    {
        var activities = new List<Activity>();
        using var listener = Listen(activities);
        ActivitySource.AddActivityListener(listener);
        var behavior = new DiagnosticsBehavior<DiagnosticProbeRequest, string>();
        var failure = Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseUnavailable()));

        var result = await behavior.Handle(
            new DiagnosticProbeRequest(),
            (_, _) => ValueTask.FromResult(failure),
            TestContext.Current.CancellationToken);

        result.ShouldFail();
        var activity = activities.Should()
            .ContainSingle(candidate => candidate.DisplayName == "mediator DiagnosticProbeRequest")
            .Subject;
        activity.GetTagItem("mediator.request").Should().Be(nameof(DiagnosticProbeRequest));
        activity.GetTagItem("resul_tus.success").Should().Be(false);
        activity.GetTagItem("resul_tus.error_type").Should().Be(ErrorType.Unexpected.ToString());
        activity.GetTagItem("resul_tus.error_code").Should().Be("DATABASE_UNAVAILABLE");
    }
}
