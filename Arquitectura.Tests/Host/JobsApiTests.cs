using System.Net;
using System.Text.Json;
using Arquitectura.Host.Web.Jobs;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Hangfire.Storage;
using Hangfire.Storage.Monitoring;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using ResulTus;
using ResulTus.Testing;
using ResulTus.Validation;
using Xunit;

namespace Arquitectura.Tests.Host;

/// <summary>Job target used by the Hangfire jobs API tests.</summary>
public static class JobsApiTestJobs
{
    /// <summary>Sample Hangfire job method.</summary>
    /// <param name="userId">The sample argument.</param>
    public static void SampleJob(int userId) => _ = userId;
}

public class HangfireJobsStoreTests
{
    private static Job CreateJob(int argument = 42, string? queue = null)
    {
        var method = typeof(JobsApiTestJobs).GetMethod(
            nameof(JobsApiTestJobs.SampleJob),
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;

        return queue is null
            ? new Job(typeof(JobsApiTestJobs), method, [argument])
            : new Job(typeof(JobsApiTestJobs), method, [argument], queue);
    }

    private sealed class FakeJobStorage(IMonitoringApi monitoring) : JobStorage
    {
        public override IMonitoringApi GetMonitoringApi() => monitoring;

        public override IStorageConnection GetConnection() => throw new NotSupportedException();
    }

    private static (HangfireJobsStore Store, Mock<IMonitoringApi> Monitoring) CreateStore()
    {
        var monitoring = new Mock<IMonitoringApi>();
        return (new HangfireJobsStore(new FakeJobStorage(monitoring.Object)), monitoring);
    }

    [Fact]
    public void GetStats_MapsStatisticsAndQueues()
    {
        var (store, monitoring) = CreateStore();
        monitoring.Setup(x => x.GetStatistics()).Returns(new StatisticsDto
        {
            Servers = 2,
            Recurring = 4,
            Enqueued = 3,
            Queues = 2,
            Scheduled = 5,
            Processing = 1,
            Succeeded = 10,
            Failed = 2,
            Deleted = 1
        });
        monitoring.Setup(x => x.Queues()).Returns(
        [
            new QueueWithTopEnqueuedJobsDto { Name = "default", Length = 3 },
            new QueueWithTopEnqueuedJobsDto { Name = "exports", Length = 1 }
        ]);

        var stats = store.GetStats();

        stats.Servers.Should().Be(2);
        stats.Recurring.Should().Be(4);
        stats.Enqueued.Should().Be(3);
        stats.Queues.Should().Be(2);
        stats.Scheduled.Should().Be(5);
        stats.Processing.Should().Be(1);
        stats.Succeeded.Should().Be(10);
        stats.Failed.Should().Be(2);
        stats.Deleted.Should().Be(1);
        stats.QueueDetails.Should().BeEquivalentTo(
        [
            new JobQueueDto("default", 3),
            new JobQueueDto("exports", 1)
        ]);
    }

    [Fact]
    public void GetFailedJobs_MapsSummariesWithoutPayloadOrExceptionText()
    {
        var (store, monitoring) = CreateStore();
        var failedAt = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
        var list = new JobList<FailedJobDto>([new KeyValuePair<string, FailedJobDto>(
            "42",
            new FailedJobDto
            {
                Job = CreateJob(argument: 987654),
                FailedAt = failedAt,
                Reason = "Failed!",
                ExceptionType = "System.InvalidOperationException",
                ExceptionMessage = "secret-exception-message",
                ExceptionDetails = "secret-exception-details",
                StateData = new Dictionary<string, string> { ["payload"] = "secret-state-data" }
            })]);
        monitoring.Setup(x => x.FailedJobs(0, 20)).Returns(list);
        monitoring.Setup(x => x.FailedCount()).Returns(7);

        var page = store.GetFailedJobs(0, 20);

        page.Total.Should().Be(7);
        page.From.Should().Be(0);
        page.Count.Should().Be(20);
        page.Items.Should().ContainSingle();
        var item = page.Items[0];
        item.JobId.Should().Be("42");
        item.JobType.Should().Be(typeof(JobsApiTestJobs).FullName);
        item.Method.Should().Be(nameof(JobsApiTestJobs.SampleJob));
        item.FailedAt.Should().Be(failedAt);
        item.Reason.Should().Be("Failed!");
        item.ExceptionType.Should().Be("System.InvalidOperationException");

        var json = JsonSerializer.Serialize(page, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.Should().NotContain("secret");
        json.Should().NotContain("987654");
    }

    [Fact]
    public void GetJob_MapsHistoryNewestFirstAndOmitsArguments()
    {
        var (store, monitoring) = CreateStore();
        var older = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
        var newer = new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
        monitoring.Setup(x => x.JobDetails("42")).Returns(new JobDetailsDto
        {
            Job = CreateJob(argument: 987654, queue: "critical"),
            CreatedAt = older,
            ExpireAt = newer,
            History =
            [
                new StateHistoryDto { StateName = "Failed", Reason = "Failed!", CreatedAt = newer },
                new StateHistoryDto { StateName = "Enqueued", Reason = "Created", CreatedAt = older }
            ]
        });

        var job = store.GetJob("42");

        job.Should().NotBeNull();
        job!.Id.Should().Be("42");
        job.JobType.Should().Be(typeof(JobsApiTestJobs).FullName);
        job.Method.Should().Be(nameof(JobsApiTestJobs.SampleJob));
        job.Queue.Should().Be("critical");
        job.CurrentState.Should().Be("Failed");
        job.History.Select(entry => entry.State).Should().Equal("Failed", "Enqueued");

        var json = JsonSerializer.Serialize(job, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.Should().NotContain("987654");
    }

    [Fact]
    public void GetJob_NonNumericIdOrMissingJob_ReturnsNull()
    {
        var (store, monitoring) = CreateStore();
        monitoring.Setup(x => x.JobDetails("42")).Returns((JobDetailsDto)null!);

        store.GetJob("missing-job").Should().BeNull();
        store.GetJob("0").Should().BeNull();
        store.GetJob("-5").Should().BeNull();
        monitoring.Verify(x => x.JobDetails("missing-job"), Times.Never);

        store.GetJob("42").Should().BeNull();
    }
}

public class HangfireJobsServiceTests
{
    private static (HangfireJobsService Service, Mock<IHangfireJobsStore> Store, Mock<IRecurringJobManager> Recurring, Mock<IBackgroundJobClient> Client) CreateService()
    {
        var store = new Mock<IHangfireJobsStore>();
        var recurring = new Mock<IRecurringJobManager>();
        var client = new Mock<IBackgroundJobClient>();
        var service = new HangfireJobsService(store.Object, recurring.Object, client.Object);
        return (service, store, recurring, client);
    }

    private static JobDetailsSummaryDto Details(string? queue = "default") =>
        new("42", "Type", "Method", queue, null, null, "Failed", []);

    [Fact]
    public void Reads_DelegateToTheStore()
    {
        var (service, store, _, _) = CreateService();
        var stats = new JobStatsDto(1, 4, 2, 1, 0, 0, 5, 1, 0, []);
        var recurring = new List<RecurringJobSummaryDto>
        {
            new("cleanup", "0 2 * * *", "default", "Type", "Method", null, null, null, null, null, "UTC", false)
        };
        var failed = new FailedJobsPageDto(0, 0, 20, []);
        store.Setup(x => x.GetStats()).Returns(stats);
        store.Setup(x => x.GetRecurringJobs()).Returns(recurring);
        store.Setup(x => x.GetFailedJobs(0, 20)).Returns(failed);
        store.Setup(x => x.GetJob("42")).Returns(Details());

        service.GetStats().ShouldSucceed().Should().BeSameAs(stats);
        service.GetRecurringJobs().ShouldSucceed().Should().BeSameAs(recurring);
        service.GetFailedJobs(0, 20).ShouldSucceed().Should().BeSameAs(failed);
        service.GetJob("42").ShouldSucceed().Should().NotBeNull();
        service.GetJob("not-numeric").ShouldFail().Error.Code.Should().Be("JOB_NOT_FOUND");
        store.Verify(x => x.GetJob("not-numeric"), Times.Never);
    }

    [Fact]
    public void GetFailedJobs_ValidatesPagingBeforeReadingTheStore()
    {
        var (service, store, _, _) = CreateService();

        var failure = service.GetFailedJobs(-1, 0).ShouldFail();

        failure.Error.Code.Should().Be("VALIDATION_ERROR");
        failure.ValidationErrors!.Issues.Select(issue => issue.Field).Should().Equal("from", "count");
        store.Verify(x => x.GetFailedJobs(It.IsAny<int>(), It.IsAny<int>()), Times.Never);

        store.Setup(x => x.GetFailedJobs(0, 20)).Returns(new FailedJobsPageDto(0, 0, 20, []));
        service.GetFailedJobs(0, 20).ShouldSucceed().Total.Should().Be(0);
        store.Verify(x => x.GetFailedJobs(0, 20), Times.Once);
    }

    [Fact]
    public void TriggerRecurringJob_RequiresAnExistingJob()
    {
        var (service, store, recurring, _) = CreateService();
        store.Setup(x => x.GetRecurringJobs()).Returns(
        [
            new RecurringJobSummaryDto("cleanup", "0 2 * * *", "default", "Type", "Method", null, null, null, null, null, "UTC", false)
        ]);

        service.TriggerRecurringJob("cleanup").ShouldSucceed()
            .Should().Be(new JobActionResponse("cleanup", "Triggered"));
        recurring.Verify(x => x.Trigger("cleanup"), Times.Once);

        service.TriggerRecurringJob("missing").ShouldFail().Error.Code.Should().Be("RECURRING_JOB_NOT_FOUND");
        recurring.Verify(x => x.Trigger("missing"), Times.Never);

        service.TriggerRecurringJob(" ").ShouldFail().Error.Code.Should().Be("RECURRING_JOB_NOT_FOUND");
    }

    [Fact]
    public void RetryJob_RequeuesOnTheOriginalQueueOrDefault()
    {
        var (service, store, _, client) = CreateService();
        IState? captured = null;
        client.Setup(x => x.ChangeState("42", It.IsAny<IState>(), It.IsAny<string>()))
            .Callback<string, IState, string>((_, state, _) => captured = state)
            .Returns(true);
        store.Setup(x => x.GetJob("42")).Returns(Details("critical"));

        service.RetryJob("42").ShouldSucceed().Should().Be(new JobActionResponse("42", "Enqueued"));
        captured.Should().BeOfType<EnqueuedState>().Which.Queue.Should().Be("critical");

        store.Setup(x => x.GetJob("43")).Returns(Details(queue: null));
        client.Setup(x => x.ChangeState("43", It.IsAny<IState>(), It.IsAny<string>()))
            .Callback<string, IState, string>((_, state, _) => captured = state)
            .Returns(true);

        service.RetryJob("43").ShouldSucceed().Should().Be(new JobActionResponse("43", "Enqueued"));
        captured.Should().BeOfType<EnqueuedState>().Which.Queue.Should().Be("default");
    }

    [Fact]
    public void Mutations_RejectUnknownOrNonNumericIds()
    {
        var (service, store, _, client) = CreateService();

        service.RetryJob("missing").ShouldFail().Error.Code.Should().Be("JOB_NOT_FOUND");
        service.DeleteJob("missing").ShouldFail().Error.Code.Should().Be("JOB_NOT_FOUND");
        store.Verify(x => x.GetJob("missing"), Times.Never);

        store.Setup(x => x.GetJob("42")).Returns((JobDetailsSummaryDto?)null);
        service.RetryJob("42").ShouldFail().Error.Code.Should().Be("JOB_NOT_FOUND");
        service.DeleteJob("42").ShouldFail().Error.Code.Should().Be("JOB_NOT_FOUND");
        client.Verify(
            x => x.ChangeState(It.IsAny<string>(), It.IsAny<IState>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public void DeleteJob_MovesJobToDeletedState()
    {
        var (service, store, _, client) = CreateService();
        store.Setup(x => x.GetJob("42")).Returns(Details());
        client.Setup(x => x.ChangeState("42", It.IsAny<DeletedState>(), It.IsAny<string>())).Returns(true);

        service.DeleteJob("42").ShouldSucceed();
        client.Verify(x => x.ChangeState("42", It.IsAny<DeletedState>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void DisabledService_ReportsUnavailable()
    {
        var service = new DisabledHangfireJobsService();

        service.GetStats().ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.GetRecurringJobs().ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.TriggerRecurringJob("cleanup").ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.GetFailedJobs(0, 20).ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.GetJob("42").ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.RetryJob("42").ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
        service.DeleteJob("42").ShouldFail().Error.Code.Should().Be("JOBS_UNAVAILABLE");
    }
}

public class JobsApiAuthorizationFilterTests
{
    private sealed class TestFilterContext(HttpContext httpContext) : EndpointFilterInvocationContext
    {
        public override HttpContext HttpContext { get; } = httpContext;

        public override IList<object?> Arguments { get; } = [];

        public override T GetArgument<T>(int index) => (T)Arguments[index]!;
    }

    private static async Task<(object? Result, bool NextCalled)> InvokeAsync(
        string environmentName,
        IPAddress? remoteIp)
    {
        var nextCalled = false;
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(environmentName);
        var filter = new JobsApiAuthorizationFilter(environment.Object);
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = remoteIp;
        var context = new TestFilterContext(httpContext);
        var result = await filter.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return ValueTask.FromResult<object?>(Results.Ok());
        });
        return (result, nextCalled);
    }

    [Fact]
    public async Task Development_AllowsLoopbackOnly()
    {
        var loopback = await InvokeAsync("Development", IPAddress.Loopback);
        loopback.NextCalled.Should().BeTrue();

        var remote = await InvokeAsync("Development", IPAddress.Parse("10.0.0.5"));
        remote.NextCalled.Should().BeFalse();
        var problem = remote.Result.Should().BeOfType<ProblemHttpResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status403Forbidden);

        var unknown = await InvokeAsync("Development", null);
        unknown.NextCalled.Should().BeFalse();
        unknown.Result.Should().BeOfType<ProblemHttpResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task Production_RejectsWithoutVerifiedMachineCredential()
    {
        var result = await InvokeAsync("Production", IPAddress.Parse("10.0.0.5"));

        result.NextCalled.Should().BeFalse();
    }
}

public class JobsApiEndpointProbeTests
{
    private const string TestJwtKey = "jobs-api-endpoint-probe-signing-key-0123456789";
    private const string TestApiKey = "jobs-api-test-key";

    private sealed class FakeJobsService : IHangfireJobsService
    {
        public Result<JobStatsDto, RequestError> GetStats() =>
            Result<JobStatsDto, RequestError>.Success(
                new JobStatsDto(1, 4, 2, 1, 0, 0, 5, 1, 0, [new JobQueueDto("default", 2)]));

        public Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError> GetRecurringJobs() =>
            Result<IReadOnlyList<RecurringJobSummaryDto>, RequestError>.Success(
            [
                new("cleanup", "0 2 * * *", "default", "Modules.Weather.Infrastructure.Jobs.WeatherForecastJobs",
                    "CleanupOldForecasts", null, null, null, null, null, "UTC", false)
            ]);

        public Result<JobActionResponse, RequestError> TriggerRecurringJob(string id) =>
            id == "missing"
                ? Failure<JobActionResponse>(JobsErrors.RecurringJobNotFound(id))
                : Result<JobActionResponse, RequestError>.Success(new JobActionResponse(id, "Triggered"));

        public Result<FailedJobsPageDto, RequestError> GetFailedJobs(int from, int count)
        {
            var validationErrors = JobQueryRules.ValidateFailedJobs(from, count);
            if (validationErrors is not null)
            {
                return Result<FailedJobsPageDto, RequestError>.Failure(
                    new RequestError(CommonErrors.ValidationError(), validationErrors));
            }

            return Result<FailedJobsPageDto, RequestError>.Success(new FailedJobsPageDto(
                1,
                from,
                count,
                [new FailedJobSummaryDto("job-1", "Type", "Method", null, "Failed!", "System.Exception")]));
        }

        public Result<JobDetailsSummaryDto, RequestError> GetJob(string jobId) =>
            jobId == "missing"
                ? Failure<JobDetailsSummaryDto>(JobsErrors.JobNotFound(jobId))
                : Result<JobDetailsSummaryDto, RequestError>.Success(
                    new JobDetailsSummaryDto("job-1", "Type", "Method", "default", null, null, "Failed", []));

        public Result<JobActionResponse, RequestError> RetryJob(string jobId) =>
            jobId == "missing"
                ? Failure<JobActionResponse>(JobsErrors.JobNotFound(jobId))
                : Result<JobActionResponse, RequestError>.Success(new JobActionResponse(jobId, "Enqueued"));

        public Result<Unit, RequestError> DeleteJob(string jobId) =>
            jobId == "missing"
                ? Failure<Unit>(JobsErrors.JobNotFound(jobId))
                : Result<Unit, RequestError>.Success(Unit.Value);

        private static Result<T, RequestError> Failure<T>(Error error) =>
            Result<T, RequestError>.Failure(RequestError.From(error));
    }

    private sealed class LoopbackStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    context.Connection.RemoteIpAddress = IPAddress.Loopback;
                    await nextMiddleware();
                });
                next(app);
            };
    }

    private static HttpClient CreateClient(
        string environment,
        bool jobsApiEnabled,
        IHangfireJobsService? service = null,
        bool loopback = false,
        bool productionApiKey = false)
    {
        var factory = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
                builder.UseEnvironment(environment);
                builder.UseSetting("Jwt:Key", TestJwtKey);
                builder.UseSetting("Jobs:Api:Enabled", jobsApiEnabled ? "true" : "false");
                if (productionApiKey)
                {
                    builder.UseSetting("Jobs:Api:Key", TestApiKey);
                }

                builder.ConfigureTestServices(services =>
                {
                    if (service is not null)
                    {
                        services.RemoveAll<IHangfireJobsService>();
                        services.AddScoped<IHangfireJobsService>(_ => service);
                    }

                    if (loopback)
                    {
                        services.AddSingleton<IStartupFilter, LoopbackStartupFilter>();
                    }
                });
            });

        return factory.CreateClient();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static HttpRequestMessage WithApiKey(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-API-Key", TestApiKey);
        return request;
    }

    [Fact]
    public async Task Disabled_Returns404()
    {
        var client = CreateClient("Development", jobsApiEnabled: false);

        var response = await client.GetAsync("/api/jobs/stats", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Production_RequiresApiKey()
    {
        var client = CreateClient("Production", jobsApiEnabled: true, service: new FakeJobsService(), productionApiKey: true);

        var response = await client.GetAsync("/api/jobs/stats", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Production_RejectsGeneralMachineKeyForJobs()
    {
        using var root = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", TestJwtKey);
            builder.UseSetting("Jobs:Api:Enabled", "true");
            builder.UseSetting("Jobs:Api:Key", TestApiKey);
            builder.UseSetting("ApiKey:Key", "separate-machine-test-key");
        });
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/jobs/stats");
        request.Headers.Add("X-API-Key", "separate-machine-test-key");
        using var response = await client.SendAsync(request, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Production_RejectsReusedMachineKeyForJobs()
    {
        using var root = new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", TestJwtKey);
            builder.UseSetting("Jobs:Api:Enabled", "true");
            builder.UseSetting("Jobs:Api:Key", TestApiKey);
            builder.UseSetting("ApiKey:Key", TestApiKey);
        });
        using var client = factory.CreateClient();
        using var response = await client.SendAsync(WithApiKey(HttpMethod.Get, "/api/jobs/stats"), Token);
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Production_WithoutHangfire_Returns503Unavailable()
    {
        var client = CreateClient("Production", jobsApiEnabled: true, productionApiKey: true);

        var response = await client.SendAsync(WithApiKey(HttpMethod.Get, "/api/jobs/stats"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("JOBS_UNAVAILABLE");

        var invalidPaging = await client.SendAsync(
            WithApiKey(HttpMethod.Get, "/api/jobs/failed?count=0"),
            Token);
        invalidPaging.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await invalidPaging.Content.ReadAsStringAsync(Token)).Should().Contain("JOBS_UNAVAILABLE");
    }

    [Fact]
    public async Task Development_NonLoopback_Returns403()
    {
        var client = CreateClient("Development", jobsApiEnabled: true, service: new FakeJobsService());

        var response = await client.GetAsync("/api/jobs/stats", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("JOBS_API_FORBIDDEN");
    }

    [Fact]
    public async Task Development_Loopback_ExposesTheWholeSurface()
    {
        var client = CreateClient("Development", jobsApiEnabled: true, service: new FakeJobsService(), loopback: true);

        (await client.GetAsync("/api/jobs/stats", Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/jobs/recurring", Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync("/api/jobs/recurring/cleanup/trigger", null, Token)).StatusCode
            .Should().Be(HttpStatusCode.Accepted);
        (await client.PostAsync("/api/jobs/recurring/missing/trigger", null, Token)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/jobs/failed?from=0&count=10", Token)).StatusCode
            .Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/jobs/failed?count=0", Token)).StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await client.GetAsync("/api/jobs/job-1", Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/jobs/missing", Token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.PostAsync("/api/jobs/job-1/retry", null, Token)).StatusCode
            .Should().Be(HttpStatusCode.Accepted);
        (await client.DeleteAsync("/api/jobs/job-1", Token)).StatusCode
            .Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Development_Loopback_ErrorsCarryTheRfc9457CodesAndFields()
    {
        var client = CreateClient("Development", jobsApiEnabled: true, service: new FakeJobsService(), loopback: true);

        var missing = await client.GetAsync("/api/jobs/missing", Token);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await missing.Content.ReadAsStringAsync(Token)).Should().Contain("\"code\":\"JOB_NOT_FOUND\"");

        var invalid = await client.GetAsync("/api/jobs/failed?from=-1&count=0", Token);
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await invalid.Content.ReadAsStringAsync(Token);
        body.Should().Contain("\"errors\"");
        body.Should().Contain("from");
        body.Should().Contain("count");
    }
}
