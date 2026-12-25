using System.Diagnostics;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Modules.Auth.Contracts;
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
    public async Task GeneratedMediator_ValidationRejectionPublishesErrorSpan()
    {
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseEnvironment("Development");
            builder.UseSetting("Jwt:Key", "diagnostic-validation-test-key-0123456789");
        });
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        using var parent = new Activity("validation-diagnostics-probe").Start();
        var activities = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ResultDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.ParentId == parent.Id && activity.DisplayName == "mediator LoginCommand")
                    activities.Enqueue(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);

        var result = await sender.Send(new LoginCommand(new LoginRequest("bad", "")),
            TestContext.Current.CancellationToken);

        result.ShouldFail().Error.Code.Should().Be("VALIDATION_ERROR");
        var activity = activities.Should().ContainSingle().Subject;
        activity.GetTagItem("resul_tus.success").Should().Be(false);
        activity.GetTagItem("resul_tus.error_type").Should().Be(ErrorType.Validation.ToString());
        activity.GetTagItem("resul_tus.error_code").Should().Be("VALIDATION_ERROR");
    }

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
