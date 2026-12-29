using System.Diagnostics;
using System.Text.Json;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Modules.Auth.Contracts;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using BuildingBlocks.Infrastructure.Notifications;
using BuildingBlocks.AspNetCore;
using Modules.DataTable.Errors;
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

    private sealed record RedactionProbeRequest : IRequest<string>;

    private sealed class RedactionProbeLogger : ILogger<LoggingBehavior<RedactionProbeRequest, string>>
    {
        public List<(LogLevel Level, string Text, KeyValuePair<string, object?>[] Fields)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception),
                state is IEnumerable<KeyValuePair<string, object?>> fields ? fields.ToArray() : []));
    }

    [Fact]
    public async Task HandlerFailure_RedactsObservabilityButPreservesResultAndProblemDetails()
    {
        const string marker = "synthetic-grid-column-205";
        var error = RequestError.From(DataTableErrors.InvalidFilterColumn(marker));
        var failure = Result<string, RequestError>.Failure(error);
        var logger = new RedactionProbeLogger();
        var logging = new LoggingBehavior<RedactionProbeRequest, string>(logger, new NullFailureAlertQueue(), new FakeTimeProvider());
        var diagnostics = new DiagnosticsBehavior<RedactionProbeRequest, string>();
        using var parent = new Activity("result-redaction-probe").SetIdFormat(ActivityIdFormat.W3C).Start();
        var activities = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ResultDiagnostics.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.ParentId == parent.Id && activity.DisplayName == "mediator RedactionProbeRequest")
                    activities.Enqueue(activity);
            }
        };
        ActivitySource.AddActivityListener(listener);

        var result = await diagnostics.Handle(new RedactionProbeRequest(),
            (request, ct) => logging.Handle(request, (_, _) => ValueTask.FromResult(failure), ct),
            TestContext.Current.CancellationToken);

        result.ShouldFail().Should().BeSameAs(error);
        var entry = logger.Entries.Should().ContainSingle(x => x.Level == LogLevel.Information).Subject;
        entry.Fields.Should().Contain(x => x.Key == "ErrorCode" && Equals(x.Value, error.Error.Code));
        entry.Fields.Should().Contain(x => x.Key == "ErrorType" && x.Value != null && x.Value.ToString() == "Validation");
        entry.Fields.Should().NotContain(x => x.Key == "ErrorMessage");
        logger.Entries.Should().OnlyContain(x => !x.Text.Contains(marker));
        logger.Entries.SelectMany(x => x.Fields).Should().NotContain(x =>
            x.Key.Contains(marker) || (x.Value != null && x.Value.ToString()!.Contains(marker)));

        var activity = activities.Should().ContainSingle().Subject;
        activity.TraceId.Should().Be(parent.TraceId);
        activity.Status.Should().Be(ActivityStatusCode.Error);
        activity.StatusDescription.Should().BeNullOrEmpty();
        activity.GetTagItem("resul_tus.success").Should().Be(false);
        activity.GetTagItem("resul_tus.error_type").Should().Be("Validation");
        activity.GetTagItem("resul_tus.error_code").Should().Be(error.Error.Code);
        activity.TagObjects.Concat(activity.Events.SelectMany(x => x.Tags)).Should().NotContain(x =>
            x.Key.Contains(marker) || (x.Value != null && x.Value.ToString()!.Contains(marker)));

        using var services = new ServiceCollection().AddLogging().AddOptions().BuildServiceProvider();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = body;
        await result.ToHttpResult().ExecuteAsync(context);
        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        context.Response.ContentType.Should().StartWith("application/problem+json");
        body.Position = 0;
        using var problem = await JsonDocument.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken);
        problem.RootElement.GetProperty("code").GetString().Should().Be(error.Error.Code);
        problem.RootElement.GetProperty("detail").GetString().Should().Be(error.Error.Message);
        problem.RootElement.GetProperty("detail").GetString().Should().Contain(marker);
    }
}

public sealed class GeneratedDiagnosticsHostTests
{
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
        activity.StatusDescription.Should().BeNullOrEmpty();
    }
}
