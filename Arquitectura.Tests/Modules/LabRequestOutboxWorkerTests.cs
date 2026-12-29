using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Jobs;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Modules.LabRequests.Infrastructure.DependencyInjection;
using Modules.LabRequests.Infrastructure.Jobs;
using Modules.LabRequests.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class LabRequestOutboxWorkerTests
{
    private static LabRequestOutboxEvent Event()
    {
        var now=DateTimeOffset.UtcNow;
        return new(Guid.NewGuid(),2,42,43,3,"lab-request.submitted","submitted",now,Guid.NewGuid().ToString("N"),
            Guid.NewGuid(),now.AddMinutes(2),1);
    }

    [Theory]
    [InlineData(true,null,true)]
    [InlineData(true,"false",false)]
    [InlineData(false,null,false)]
    public void HostedWorkerRegistrationRequiresConfiguredDatabaseAndEnabledOption(bool databaseConfigured,string? enabled,bool expected)
    {
        var settings=new Dictionary<string,string?>();
        if(databaseConfigured)
            settings["ConnectionStrings:DefaultConnection"]="Server=localhost;Database=LabFixture;Integrated Security=true";
        if(enabled is not null)
            settings["LabRequests:Outbox:Enabled"]=enabled;
        var configuration=new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        using var services=new ServiceCollection().AddLogging().AddLabRequestsModule(configuration).BuildServiceProvider();
        services.GetServices<IHostedService>().OfType<LabRequestOutboxWorker>().Should().HaveCount(expected?1:0);
        services.GetServices<LabRequestOutboxConsumerRequirement>().Select(x=>x.Name)
            .Should().Equal(LabRequestLocalReceiptConsumer.ConsumerName);
        // No worker is started and no fixture database connection is attempted in this composition test.
    }

    [Fact]
    public async Task AbsentOrUndeclaredReceiverFailsBeforeClaim()
    {
        var token=TestContext.Current.CancellationToken;
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var receiver=new Mock<ILabRequestOutboxConsumer>();
        receiver.SetupGet(x=>x.Name).Returns("unexpected");
        foreach(var requirements in new[] { Array.Empty<string>(),new[]{"expected"},new[]{"expected","expected"} })
        {
            var services=new ServiceCollection();
            services.AddSingleton(repository.Object);
            services.AddSingleton(receiver.Object);
            foreach(var requirement in requirements)services.AddSingleton(new LabRequestOutboxConsumerRequirement(requirement));
            using var provider=services.BuildServiceProvider();
            var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
            (await worker.DispatchAsync(token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_CONSUMER_CONFIGURATION");
        }
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AckOnlyAfterAllNamedReceiversSucceeded()
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var first=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        var second=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        first.SetupGet(x=>x.Name).Returns("a-local");
        second.SetupGet(x=>x.Name).Returns("b-receiver");
        var calls=new List<string>();
        repository.Setup(x=>x.ClaimAsync(20,120,token)).ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success([item]));
        first.Setup(x=>x.ConsumeAsync(item,token)).Callback(()=>calls.Add("first")).ReturnsAsync(Result.Success());
        second.Setup(x=>x.ConsumeAsync(item,token)).Callback(()=>calls.Add("second")).ReturnsAsync(Result.Success());
        repository.Setup(x=>x.CompleteAsync(item.EventId,item.LeaseId,token)).Callback(()=>calls.Add("ack")).ReturnsAsync(Result<bool>.Success(true));
        using var provider=Services(repository,first,second);
        var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
        (await worker.DispatchAsync(token)).IsSuccess.Should().BeTrue();
        calls.Should().Equal("first","second","ack");
        repository.VerifyAll();
        repository.Verify(x=>x.FailAsync(It.IsAny<Guid>(),It.IsAny<Guid>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReceiverFailureOrUnexpectedExceptionSchedulesOneRetryWithoutAckOrLeakingError(bool exceptional)
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var first=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        var second=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        first.SetupGet(x=>x.Name).Returns("a-local");
        second.SetupGet(x=>x.Name).Returns("b-receiver");
        repository.Setup(x=>x.ClaimAsync(20,120,token)).ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success([item]));
        first.Setup(x=>x.ConsumeAsync(item,token)).ReturnsAsync(Result.Success());
        if(exceptional)
            second.Setup(x=>x.ConsumeAsync(item,token)).ThrowsAsync(new InvalidOperationException("fixture internal text"));
        else
            second.Setup(x=>x.ConsumeAsync(item,token)).ReturnsAsync(Result.Failure(Error.Failure("FIXTURE_INTERNAL_CODE","fixture internal text")));
        repository.Setup(x=>x.FailAsync(item.EventId,item.LeaseId,token)).ReturnsAsync(Result<bool>.Success(true));
        using var provider=Services(repository,first,second);
        var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
        var error=(await worker.DispatchAsync(token)).ShouldFail();
        error.Code.Should().Be("LAB_OUTBOX_CONSUMER_FAILED");
        error.Message.Should().NotContain("fixture");
        repository.Verify(x=>x.FailAsync(item.EventId,item.LeaseId,token),Times.Once);
        repository.Verify(x=>x.CompleteAsync(It.IsAny<Guid>(),It.IsAny<Guid>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task LostAckAndCancellationLeaveRecoverableLease()
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var receiver=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        receiver.SetupGet(x=>x.Name).Returns("receiver");
        receiver.SetupSequence(x=>x.ConsumeAsync(item,token)).ReturnsAsync(Result.Success()).ThrowsAsync(new OperationCanceledException());
        repository.Setup(x=>x.ClaimAsync(20,120,token)).ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success([item]));
        repository.Setup(x=>x.CompleteAsync(item.EventId,item.LeaseId,token)).ReturnsAsync(Result<bool>.Success(false));
        using var provider=Services(repository,receiver);
        var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
        (await worker.DispatchAsync(token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_LEASE_LOST");
        var cancelled=()=>worker.DispatchAsync(token);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        repository.Verify(x=>x.CompleteAsync(item.EventId,item.LeaseId,token),Times.Once);
        repository.Verify(x=>x.FailAsync(It.IsAny<Guid>(),It.IsAny<Guid>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task StorageAckFailurePreservesErrorAndEmptyClaimCannotStartDelivery()
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var receiver=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        receiver.SetupGet(x=>x.Name).Returns("receiver");
        repository.SetupSequence(x=>x.ClaimAsync(20,120,token))
            .ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success([item]))
            .ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success(null!));
        receiver.Setup(x=>x.ConsumeAsync(item,token)).ReturnsAsync(Result.Success());
        repository.Setup(x=>x.CompleteAsync(item.EventId,item.LeaseId,token))
            .ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseError()));
        using var provider=Services(repository,receiver);
        var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
        (await worker.DispatchAsync(token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        (await worker.DispatchAsync(token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_CONSUMER_FAILED");
        receiver.Verify(x=>x.ConsumeAsync(item,token),Times.Once);
        repository.Verify(x=>x.CompleteAsync(item.EventId,item.LeaseId,token),Times.Once);
    }

    [Fact]
    public async Task EachClaimedAttemptStartsIndependentConsumerRootAndLinksOnlyValidOrigin()
    {
        var token=TestContext.Current.CancellationToken;
        const string origin="00-1234567890abcdef1234567890abcdef-1234567890abcdef-01";
        var first=Event() with { TraceParent=origin };
        var retry=first with { LeaseId=Guid.NewGuid(),AttemptCount=2 };
        var legacy=Event();
        var malformed=Event() with { TraceParent=origin+"extra" };
        var items=new[]{first,retry,legacy,malformed};
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var receiver=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        receiver.SetupGet(x=>x.Name).Returns("receiver");
        repository.Setup(x=>x.ClaimAsync(20,120,token)).ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success(items.ToList()));
        var active=new List<Activity>();
        var completed=new List<Activity>();
        using var listener=new ActivityListener
        {
            ShouldListenTo=source=>source.Name==DurableJobTrace.SourceName,
            Sample=(ref ActivityCreationOptions<ActivityContext> _)=>ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped=activity=>{if(items.Any(item=>Equals(activity.GetTagItem("lab.audit.correlation"),item.CorrelationId)))completed.Add(activity);}
        };
        ActivitySource.AddActivityListener(listener);
        foreach(var item in items)
        {
            receiver.Setup(x=>x.ConsumeAsync(item,token)).Callback(()=>active.Add(Activity.Current!)).ReturnsAsync(Result.Success());
            repository.Setup(x=>x.CompleteAsync(item.EventId,item.LeaseId,token)).ReturnsAsync(Result<bool>.Success(true));
        }
        using var provider=Services(repository,receiver);
        using var ambient=new Activity("unrelated-poll").SetIdFormat(ActivityIdFormat.W3C).Start();
        using var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),TimeProvider.System,new RecordingLogger<LabRequestOutboxWorker>());
        (await worker.DispatchAsync(token)).ShouldSucceed();
        Activity.Current.Should().BeSameAs(ambient);
        completed.Should().Equal(active);
        completed.Should().HaveCount(4);
        completed.Select(span=>span.TraceId).Should().OnlyHaveUniqueItems();
        foreach(var span in completed)
        {
            span.Kind.Should().Be(ActivityKind.Consumer);
            span.ParentId.Should().BeNull();
            span.TraceId.Should().NotBe(ambient.TraceId);
            span.StatusDescription.Should().BeNullOrEmpty();
            span.TagObjects.Select(tag=>tag.Key).Should().BeEquivalentTo("lab.audit.correlation","job.attempt");
            span.Baggage.Should().BeEmpty();
        }
        foreach(var span in completed.Take(2))
        {
            var link=span.Links.Should().ContainSingle().Subject;
            link.Context.TraceId.ToHexString().Should().Be("1234567890abcdef1234567890abcdef");
            link.Context.SpanId.ToHexString().Should().Be("1234567890abcdef");
            link.Context.TraceState.Should().BeNull();
        }
        completed[2].Links.Should().BeEmpty();
        completed[3].Links.Should().BeEmpty();
    }

    [Fact]
    public async Task LocalReceiverRequiresCurrentLeaseAndPreservesDatabaseFailure()
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        repository.SetupSequence(x=>x.RecordReceiptAsync(item.EventId,item.LeaseId,token))
            .ReturnsAsync(Result<bool>.Success(true)).ReturnsAsync(Result<bool>.Success(false))
            .ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseError()));
        var receiver=new LabRequestLocalReceiptConsumer(repository.Object);
        receiver.Name.Should().Be(LabRequestLocalReceiptConsumer.ConsumerName);
        (await receiver.ConsumeAsync(item,token)).IsSuccess.Should().BeTrue();
        (await receiver.ConsumeAsync(item,token)).ShouldFail().Code.Should().Be("LAB_OUTBOX_LEASE_LOST");
        (await receiver.ConsumeAsync(item,token)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
    }

    [Fact]
    public async Task PeriodicWorkerRecoversNextBoundedPassAfterDatabaseFailure()
    {
        var token=TestContext.Current.CancellationToken;
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var consumer=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        consumer.SetupGet(x=>x.Name).Returns("receiver");
        var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var passes=0;
        repository.Setup(x=>x.ClaimAsync(20,120,It.IsAny<CancellationToken>())).Returns(() =>
        {
            if(Interlocked.Increment(ref passes)==1)
            {
                first.TrySetResult();
                return Task.FromResult(Result<List<LabRequestOutboxEvent>>.Failure(CommonErrors.DatabaseError()));
            }
            second.TrySetResult();
            return Task.FromResult(Result<List<LabRequestOutboxEvent>>.Success([]));
        });
        using var provider=Services(repository,consumer);
        var time=new ObservedTimeProvider();
        var logger=new RecordingLogger<LabRequestOutboxWorker>();
        using var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),time,logger);
        await worker.StartAsync(token);
        try
        {
            var registration=await time.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            registration.DueTime.Should().Be(TimeSpan.FromSeconds(15));
            registration.Period.Should().Be(TimeSpan.FromSeconds(15));
            time.Advance(TimeSpan.FromSeconds(15)-TimeSpan.FromTicks(1));
            Volatile.Read(ref passes).Should().Be(0);
            time.Advance(TimeSpan.FromTicks(1));
            await first.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            time.Advance(TimeSpan.FromSeconds(15));
            await second.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            passes.Should().Be(2);
        }
        finally
        {
            await worker.StopAsync(token);
        }
        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue("the hosted worker stops normally, not as a fault");
        logger.Entries.Should().ContainSingle();
        repository.Verify(x=>x.ClaimAsync(20,120,It.IsAny<CancellationToken>()),Times.Exactly(2));
    }

    [Fact]
    public async Task HostedShutdownDuringDeliveryLeavesTheCurrentLeaseUnsettled()
    {
        var token=TestContext.Current.CancellationToken;
        var item=Event();
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var consumer=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        consumer.SetupGet(x=>x.Name).Returns("receiver");
        var delivering=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        repository.Setup(x=>x.ClaimAsync(20,120,It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Success([item]));
        consumer.Setup(x=>x.ConsumeAsync(item,It.IsAny<CancellationToken>()))
            .Returns(async (LabRequestOutboxEvent _,CancellationToken cancellationToken)=>
            {
                delivering.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan,cancellationToken);
                return Result.Success();
            });
        using var provider=Services(repository,consumer);
        var time=new ObservedTimeProvider();
        var logger=new RecordingLogger<LabRequestOutboxWorker>();
        using var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),time,logger);
        await worker.StartAsync(token);
        try
        {
            var registration=await time.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            registration.DueTime.Should().Be(TimeSpan.FromSeconds(15));
            registration.Period.Should().Be(TimeSpan.FromSeconds(15));
            time.Advance(TimeSpan.FromSeconds(15));
            await delivering.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
        }
        finally
        {
            await worker.StopAsync(token);
        }
        worker.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        logger.Entries.Should().BeEmpty();
        repository.Verify(x=>x.CompleteAsync(It.IsAny<Guid>(),It.IsAny<Guid>(),It.IsAny<CancellationToken>()),Times.Never);
        repository.Verify(x=>x.FailAsync(It.IsAny<Guid>(),It.IsAny<Guid>(),It.IsAny<CancellationToken>()),Times.Never);
    }

    [Fact]
    public async Task HostedShutdownBetweenCompletedPassesDoesNotScheduleAnotherPoll()
    {
        var token=TestContext.Current.CancellationToken;
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        var repository=new Mock<ILabRequestOutboxRepository>(MockBehavior.Strict);
        var consumer=new Mock<ILabRequestOutboxConsumer>(MockBehavior.Strict);
        consumer.SetupGet(x=>x.Name).Returns("receiver");
        repository.Setup(x=>x.ClaimAsync(20,120,It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<LabRequestOutboxEvent>>.Failure(CommonErrors.DatabaseError()));
        using var provider=Services(repository,consumer);
        var time=new ObservedTimeProvider();
        var logged=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var worker=new LabRequestOutboxWorker(provider.GetRequiredService<IServiceScopeFactory>(),time,new StopAfterWarningLogger(stop,logged));
        await worker.StartAsync(stop.Token);
        try
        {
            var registration=await time.TimerRegistration.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            registration.DueTime.Should().Be(TimeSpan.FromSeconds(15));
            registration.Period.Should().Be(TimeSpan.FromSeconds(15));
            time.Advance(TimeSpan.FromSeconds(15));
            await logged.Task.WaitAsync(TimeSpan.FromSeconds(5),token);
            await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5),token);
            worker.ExecuteTask.IsCompletedSuccessfully.Should().BeTrue();
            repository.Verify(x=>x.ClaimAsync(20,120,It.IsAny<CancellationToken>()),Times.Once);
        }
        finally
        {
            await worker.StopAsync(token);
        }
    }

    private sealed class StopAfterWarningLogger(CancellationTokenSource stop,TaskCompletionSource logged)
        : ILogger<LabRequestOutboxWorker>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState:notnull => null;
        public bool IsEnabled(LogLevel logLevel)=>true;
        public void Log<TState>(LogLevel logLevel,EventId eventId,TState state,Exception? exception,
            Func<TState,Exception?,string> formatter)
        {
            if(logLevel==LogLevel.Warning)
            {
                stop.Cancel();
                logged.TrySetResult();
            }
        }
    }

    private static ServiceProvider Services(Mock<ILabRequestOutboxRepository> repository,params Mock<ILabRequestOutboxConsumer>[] consumers)
    {
        var services=new ServiceCollection();
        services.AddSingleton(repository.Object);
        foreach(var consumer in consumers)
        {
            services.AddSingleton(consumer.Object);
            services.AddSingleton(new LabRequestOutboxConsumerRequirement(consumer.Object.Name));
        }
        return services.BuildServiceProvider();
    }

    // BackgroundService starts on a separate task, so observe timer registration before
    // advancing the official clock. Timer behavior and disposal remain FakeTimeProvider's.
    private sealed class ObservedTimeProvider : FakeTimeProvider
    {
        public TaskCompletionSource<(TimeSpan DueTime,TimeSpan Period)> TimerRegistration { get; }=
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ITimer CreateTimer(TimerCallback callback,object? state,TimeSpan dueTime,TimeSpan period)
        {
            var timer=base.CreateTimer(callback,state,dueTime,period);
            TimerRegistration.TrySetResult((dueTime,period));
            return timer;
        }
    }
}
