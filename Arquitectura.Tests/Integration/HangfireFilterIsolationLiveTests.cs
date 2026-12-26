using System.Collections.Concurrent;
using Arquitectura.Host.Web.Notifications;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Arquitectura.Tests.Integration;

[Collection("LabRequestOutboxIsolation")]
public sealed class HangfireFilterIsolationLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_AUTH_INTEGRATION") == "1";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "AuthLive")]
    public async Task ConcurrentHostStartupAndRealJobCreationUseOnlyTheOwningNotificationQueue()
    {
        var ct = TestContext.Current.CancellationToken;
        var before = JobFilterProviders.Providers.ToArray();
        var firstQueue = new CapturingQueue();
        var secondQueue = new CapturingQueue();
        using var root = new WebApplicationFactory<global::Program>();
        using var first = Host(root, firstQueue);
        using var second = Host(root, secondQueue);
        var startFirst = Task.Run(() => first.CreateClient(), ct);
        var startSecond = Task.Run(() => second.CreateClient(), ct);
        await Task.WhenAll(startFirst, startSecond);
        using var firstHttp = await startFirst;
        using var secondHttp = await startSecond;

        var firstFilters = first.Services.GetRequiredService<IJobFilterProvider>();
        var secondFilters = second.Services.GetRequiredService<IJobFilterProvider>();
        var job = Job.FromExpression(() => ProbeJobs.TerminalAsync());
        firstFilters.Should().NotBeSameAs(secondFilters);
        var firstNotification = firstFilters.GetFilters(job).Select(x => x.Instance)
            .OfType<JobLifecycleNotificationFilter>().Should().ContainSingle().Subject;
        var secondNotification = secondFilters.GetFilters(job).Select(x => x.Instance)
            .OfType<JobLifecycleNotificationFilter>().Should().ContainSingle().Subject;
        firstNotification.Should().NotBeSameAs(secondNotification);
        JobFilterProviders.Providers.Should().Equal(before);

        // The real Hangfire client and SQL storage apply terminal state filters,
        // not a direct simulated invocation. No workers or external delivery.
        var firstClient = first.Services.GetRequiredService<IBackgroundJobClient>();
        var secondClient = second.Services.GetRequiredService<IBackgroundJobClient>();
        var firstId = firstClient.Create(job, new SucceededState(null, 1, 1));
        var secondId = secondClient.Create(job, new SucceededState(null, 1, 1));
        var excludedId = secondClient.Create(Job.FromExpression(() => ProbeJobs.ExcludedAsync()),
            new SucceededState(null, 1, 1));
        firstId.Should().NotBeNullOrWhiteSpace();
        secondId.Should().NotBe(firstId);
        excludedId.Should().NotBeNullOrWhiteSpace();
        firstQueue.Events.Should().ContainSingle().Which.JobId.Should().Be(firstId);
        secondQueue.Events.Should().ContainSingle().Which.JobId.Should().Be(secondId);
        JobFilterProviders.Providers.Should().Equal(before);
    }

    private static WebApplicationFactory<global::Program> Host(WebApplicationFactory<global::Program> root, CapturingQueue queue) =>
        root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("LabRequests:Outbox:Enabled", "false");
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                // Isolate filter routing from schedulers/dispatchers; the other
                // AuthLive tests exercise real Hangfire worker execution.
                services.RemoveAll<IHostedService>();
                services.Replace(ServiceDescriptor.Singleton<IJobLifecycleEventQueue>(queue));
            });
        });

    private sealed class CapturingQueue : IJobLifecycleEventQueue
    {
        public ConcurrentQueue<JobLifecycleEvent> Events { get; } = new();
        public void Enqueue(JobLifecycleEvent jobEvent) => Events.Enqueue(jobEvent);
    }

    public static class ProbeJobs
    {
        public static Task TerminalAsync() => Task.CompletedTask;

        [BackgroundJobEventExcluded]
        public static Task ExcludedAsync() => Task.CompletedTask;
    }
}
