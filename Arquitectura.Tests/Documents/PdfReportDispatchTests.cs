using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PdfReportDispatchTests
{
    [Fact]
    public async Task DispatchOnlyOpaqueJobIdsAndKeepFailedEnqueuesDurable()
    {
        var token = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        var repository = new Mock<IPdfReportJobRepository>(MockBehavior.Strict);
        var queue = new Mock<IBackgroundJobQueue>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimDispatchAsync(token)).ReturnsAsync(Result<List<Guid>>.Success([id]));
        queue.Setup(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()))
            .Callback<Expression<Func<PdfReportJob, Task>>>(expression =>
            {
                var call = Assert.IsAssignableFrom<MethodCallExpression>(expression.Body);
                Assert.Equal(nameof(PdfReportJob.ExecuteAsync), call.Method.Name);
                Assert.Equal(2, call.Arguments.Count); // opaque ID and Hangfire cancellation token only
                var capturedId = Expression.Lambda<Func<Guid>>(call.Arguments[0]).Compile()();
                Assert.Equal(id, capturedId);
            }).Returns("hangfire-fixture");

        await using var provider = new ServiceCollection().AddSingleton(repository.Object).AddSingleton(queue.Object).BuildServiceProvider();
        var logger = new DocumentDurabilityLogger<PdfReportDispatchService>();
        using var dispatch = new PdfReportDispatchService(provider.GetRequiredService<IServiceScopeFactory>(), logger, new FakeTimeProvider());
        Assert.True((await dispatch.DispatchAsync(token)).IsSuccess);

        var failure = new InvalidOperationException("Disposable queue outage");
        queue.Setup(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()))
            .Throws(failure);
        var result = await dispatch.DispatchAsync(token);
        Assert.True(result.TryGetError(out var error));
        Assert.Equal("PDF_JOB_DISPATCH_FAILED", error.Code);
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, warning.Level);
        Assert.Same(failure, warning.Exception);
        Assert.Equal(id, warning.Fields["JobId"]);

        repository.Setup(x => x.ClaimDispatchAsync(token)).ReturnsAsync(Result<List<Guid>>.Failure(CommonErrors.DatabaseUnavailable()));
        Assert.True((await dispatch.DispatchAsync(token)).IsFailure);
        queue.Verify(x => x.Enqueue(It.IsAny<Expression<Func<PdfReportJob, Task>>>()), Times.Exactly(2));
    }
    [Fact]
    public async Task HostedDispatcherStopsGracefullyWithoutFaultingHostOrTouchingQueue()
    {
        var token = TestContext.Current.CancellationToken;
        var tick = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IPdfReportJobRepository>(MockBehavior.Strict);
        var queue = new Mock<IBackgroundJobQueue>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimDispatchAsync(It.IsAny<CancellationToken>()))
            .Callback(() => tick.TrySetResult()).ReturnsAsync(Result<List<Guid>>.Success([]));
        await using var provider = new ServiceCollection().AddSingleton(repository.Object).AddSingleton(queue.Object).BuildServiceProvider();
        var clock = new ObservedTimerTimeProvider();
        using var dispatch = new PdfReportDispatchService(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<PdfReportDispatchService>.Instance, clock);
        await dispatch.StartAsync(token);
        try
        {
            var registration = await clock.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(TimeSpan.FromSeconds(5), registration.DueTime);
            Assert.Equal(TimeSpan.FromSeconds(5), registration.Period);
            clock.Advance(TimeSpan.FromSeconds(5) - TimeSpan.FromTicks(1));
            Assert.False(tick.Task.IsCompleted);
            clock.Advance(TimeSpan.FromTicks(1));
            await tick.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            await dispatch.StopAsync(token);
        }
        await dispatch.StopAsync(token);
        Assert.NotNull(dispatch.ExecuteTask);
        await dispatch.ExecuteTask;
        Assert.True(dispatch.ExecuteTask.IsCompletedSuccessfully);
        clock.Advance(TimeSpan.FromSeconds(10));
        repository.Verify(x => x.ClaimDispatchAsync(It.IsAny<CancellationToken>()), Times.Once);
        repository.VerifyNoOtherCalls();
        Assert.Empty(queue.Invocations);
    }

    [Fact]
    public async Task DispatchCancellationAfterClaimNeverEnqueuesOpaqueJob()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var repository = new Mock<IPdfReportJobRepository>(MockBehavior.Strict);
        var queue = new Mock<IBackgroundJobQueue>(MockBehavior.Strict);
        repository.Setup(x => x.ClaimDispatchAsync(cts.Token)).ReturnsAsync(() =>
        {
            cts.Cancel();
            return Result<List<Guid>>.Success([Guid.NewGuid()]);
        });
        await using var provider = new ServiceCollection().AddSingleton(repository.Object)
            .AddSingleton(queue.Object).BuildServiceProvider();
        using var dispatch = new PdfReportDispatchService(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PdfReportDispatchService>.Instance, new FakeTimeProvider());

        var cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatch.DispatchAsync(cts.Token));
        Assert.Equal(cts.Token, cancellation.CancellationToken);
        Assert.Empty(queue.Invocations);
    }

    [Fact]
    public async Task HostedDispatchReportsFailedPassAndRetriesOnNextFakeTick()
    {
        var token = TestContext.Current.CancellationToken;
        var clock = new ObservedTimerTimeProvider();
        var logger = new DocumentDurabilityLogger<PdfReportDispatchService>();
        var retried = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var repository = new Mock<IPdfReportJobRepository>(MockBehavior.Strict);
        var queue = new Mock<IBackgroundJobQueue>(MockBehavior.Strict);
        var calls = 0;
        repository.Setup(x => x.ClaimDispatchAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            if (Interlocked.Increment(ref calls) == 1)
                return Result<List<Guid>>.Failure(CommonErrors.DatabaseUnavailable());
            retried.TrySetResult();
            return Result<List<Guid>>.Success([]);
        });
        await using var provider = new ServiceCollection().AddSingleton(repository.Object)
            .AddSingleton(queue.Object).BuildServiceProvider();
        using var dispatch = new PdfReportDispatchService(provider.GetRequiredService<IServiceScopeFactory>(), logger, clock);
        await dispatch.StartAsync(token);
        try
        {
            var registration = await clock.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal(TimeSpan.FromSeconds(5), registration.Period);
            clock.Advance(TimeSpan.FromSeconds(5));
            var warning = await logger.Warning.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
            Assert.Equal("DATABASE_UNAVAILABLE", warning.Fields["ErrorCode"]);
            clock.Advance(TimeSpan.FromSeconds(5));
            await retried.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            await dispatch.StopAsync(token);
        }
        repository.Verify(x => x.ClaimDispatchAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Empty(queue.Invocations);
        Assert.Single(logger.Entries);
    }
}
