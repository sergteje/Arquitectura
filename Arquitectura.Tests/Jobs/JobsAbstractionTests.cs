using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Infrastructure.Jobs;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Modules.Weather.Infrastructure.Jobs;
using Xunit;

namespace Arquitectura.Tests.Jobs;

/// <summary>Job target used by the jobs abstraction tests.</summary>
public sealed class JobsAbstractionTestJob
{
    /// <summary>Plain job method.</summary>
    /// <param name="value">A sample argument.</param>
    public Task PlainAsync(int value) => Task.CompletedTask;

    /// <summary>Job method with an explicit retry policy.</summary>
    [BackgroundJobRetry(Attempts = 3, DelaysInSeconds = new[] { 10, 20 })]
    public Task RetryAsync() => Task.CompletedTask;

    /// <summary>Job method that disables concurrent execution.</summary>
    [DisableConcurrentJobExecution(120)]
    public Task ConcurrentAsync() => Task.CompletedTask;
}

public class JobsAbstractionTests
{
    [Fact]
    public void UnavailableImplementations_Throw()
    {
        var queue = new UnavailableBackgroundJobQueue();
        queue.Invoking(q => q.Enqueue<JobsAbstractionTestJob>(job => job.PlainAsync(1)))
            .Should().Throw<InvalidOperationException>();

        var scheduler = new UnavailableRecurringJobScheduler();
        scheduler.Invoking(s => s.AddOrUpdate<JobsAbstractionTestJob>(
                "id",
                job => job.PlainAsync(1),
                "* * * * *"))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void FilterProvider_TranslatesCustomAttributes()
    {
        var provider = new BackgroundJobFilterProvider();

        var retryFilters = provider.GetFilters(
            Job.FromExpression<JobsAbstractionTestJob>(job => job.RetryAsync())).ToList();
        var retry = retryFilters.Should().ContainSingle().Subject.Instance
            .Should().BeOfType<AutomaticRetryAttribute>().Subject;
        retry.Attempts.Should().Be(3);
        retry.DelaysInSeconds.Should().Equal(10, 20);

        var concurrentFilters = provider.GetFilters(
            Job.FromExpression<JobsAbstractionTestJob>(job => job.ConcurrentAsync())).ToList();
        var concurrent = concurrentFilters.Should().ContainSingle().Subject.Instance
            .Should().BeOfType<DisableConcurrentExecutionAttribute>().Subject;
        concurrent.TimeoutSec.Should().Be(120);

        provider.GetFilters(Job.FromExpression<JobsAbstractionTestJob>(job => job.PlainAsync(1)))
            .Should().BeEmpty();
    }

    [Fact]
    public void HangfireRegistrationsKeepDefaultAndNeutralFiltersWithoutGlobalMutation()
    {
        var before = JobFilterProviders.Providers.ToArray();
        var services = new ServiceCollection();
        services.AddHangfireJobs();
        using var first = services.BuildServiceProvider();
        using var second = services.BuildServiceProvider();
        var filters = first.GetRequiredService<IJobFilterProvider>();
        filters.Should().NotBeSameAs(second.GetRequiredService<IJobFilterProvider>());
        filters.GetFilters(Job.FromExpression<JobsAbstractionTestJob>(job => job.PlainAsync(1)))
            .Select(filter => filter.Instance).OfType<AutomaticRetryAttribute>().Should().ContainSingle();
        filters.GetFilters(Job.FromExpression<JobsAbstractionTestJob>(job => job.RetryAsync()))
            .Select(filter => filter.Instance).OfType<AutomaticRetryAttribute>().Should().ContainSingle()
            .Which.Attempts.Should().Be(3);
        filters.GetFilters(Job.FromExpression<JobsAbstractionTestJob>(job => job.ConcurrentAsync()))
            .Select(filter => filter.Instance).OfType<DisableConcurrentExecutionAttribute>().Should().ContainSingle()
            .Which.TimeoutSec.Should().Be(120);
        JobFilterProviders.Providers.Should().Equal(before);
    }

    [Fact]
    public void HangfireBackgroundJobQueue_EnqueuesThroughClient()
    {
        var client = new Mock<IBackgroundJobClient>();
        Job? captured = null;
        client.Setup(x => x.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Callback<Job, IState>((job, _) => captured = job)
            .Returns("job-42");
        var services = new ServiceCollection();
        services.AddSingleton(client.Object);
        using var provider = services.BuildServiceProvider();
        var queue = new HangfireBackgroundJobQueue(provider.GetRequiredService<IServiceScopeFactory>());

        var id = queue.Enqueue<JobsAbstractionTestJob>(job => job.PlainAsync(7));

        id.Should().Be("job-42");
        captured.Should().NotBeNull();
        captured!.Type.Should().Be(typeof(JobsAbstractionTestJob));
        captured.Args.Should().Equal(7);
    }

    [Fact]
    public void HangfireBackgroundJobQueue_WithoutClient_Throws()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var queue = new HangfireBackgroundJobQueue(provider.GetRequiredService<IServiceScopeFactory>());

        queue.Invoking(q => q.Enqueue<JobsAbstractionTestJob>(job => job.PlainAsync(1)))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void HangfireRecurringJobScheduler_AddsOrUpdatesThroughManager()
    {
        var manager = new Mock<IRecurringJobManager>();
        Job? captured = null;
        string? capturedCron = null;
        manager.Setup(x => x.AddOrUpdate(
                "weather-check",
                It.IsAny<Job>(),
                It.IsAny<string>(),
                It.IsAny<RecurringJobOptions>()))
            .Callback<string, Job, string, RecurringJobOptions>((_, job, cron, _) =>
            {
                captured = job;
                capturedCron = cron;
            });
        var scheduler = new HangfireRecurringJobScheduler(manager.Object);

        scheduler.AddOrUpdate<JobsAbstractionTestJob>(
            "weather-check",
            job => job.PlainAsync(1),
            "*/30 * * * *");

        captured.Should().NotBeNull();
        captured!.Type.Should().Be(typeof(JobsAbstractionTestJob));
        capturedCron.Should().Be("*/30 * * * *");
    }

    [Fact]
    public void WeatherJobScheduler_SchedulesThroughSharedScheduler()
    {
        var scheduler = new Mock<IRecurringJobScheduler>();
        var weather = new WeatherJobScheduler(scheduler.Object);

        weather.ScheduleCleanupOldForecasts();
        weather.ScheduleDailyReport();
        weather.ScheduleWeatherCheck();
        weather.ScheduleExternalSync();

        scheduler.Verify(s => s.AddOrUpdate<WeatherForecastJobs>(
            "cleanup-old-forecasts",
            It.IsAny<Expression<Func<WeatherForecastJobs, Task>>>(),
            "0 2 * * *"), Times.Once);
        scheduler.Verify(s => s.AddOrUpdate<WeatherForecastJobs>(
            "external-sync",
            It.IsAny<Expression<Func<WeatherForecastJobs, Task>>>(),
            "0 * * * *"), Times.Once);
    }
}
