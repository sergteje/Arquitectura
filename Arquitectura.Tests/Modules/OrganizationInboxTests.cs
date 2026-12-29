using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Jobs;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Modules.Notifications.Contracts;
using Modules.Notifications.Errors;
using Modules.Notifications.Features;
using Modules.Notifications.Infrastructure.Jobs;
using Modules.Notifications.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationInboxTests
{
    private const long Org = 9007199254740993L;

    [Fact]
    public async Task ValidReadsAndMarksUseExactlyTheSignedActorRatherThanAnyPayloadIdentity()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var page = new OrganizationNotificationPageDto(
            [new("9223372036854775807", "9007199254740995", "lab-request.submitted", DateTimeOffset.UtcNow, false)],
            null, "1");
        repository.Setup(x => x.ListAsync(Org, 42, long.MaxValue, 30, ct))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Success(page));
        repository.Setup(x => x.MarkReadAsync(Org, 42, long.MaxValue, ct))
            .ReturnsAsync(Result<bool>.Success(true));
        var inbox = new OrganizationInbox(actor.Object, repository.Object);

        (await inbox.ListAsync(new(Org, long.MaxValue.ToString(), 30), ct)).ShouldSucceed().Should().Be(page);
        (await inbox.MarkReadAsync(new(Org, long.MaxValue.ToString()), ct)).ShouldSucceed().Should().BeTrue();
        repository.VerifyAll();
    }

    [Fact]
    public async Task MissingActorOrMalformedCursorIsResultAndNeverReachesSql()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(false);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var inbox = new OrganizationInbox(actor.Object, repository.Object);

        (await inbox.ListAsync(new(Org, null, 30), ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await inbox.MarkReadAsync(new(Org, "1"), ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        (await inbox.ListAsync(new(0, null, 30), ct)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        foreach (var invalid in new[] { "0", "01", "+1", "-1", "9223372036854775808", " 1" })
        {
            (await inbox.ListAsync(new(Org, invalid, 30), ct)).ShouldFail().Code.Should().Be("NOTIFICATION_INVALID");
            (await inbox.MarkReadAsync(new(Org, invalid), ct)).ShouldFail().Code.Should().Be("NOTIFICATION_INVALID");
        }
        foreach (var limit in new[] { 0, 101 })
            (await inbox.ListAsync(new(Org, null, limit), ct)).ShouldFail().Code.Should().Be("NOTIFICATION_INVALID");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task RevokedGrantAndForeignNotificationAreNotRecoveredFromAnyEarlierScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        repository.SetupSequence(x => x.ListAsync(Org, 42, null, 30, ct))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Success(new([], null, "0")))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Failure(OrganizationNotificationErrors.Forbidden()));
        repository.Setup(x => x.MarkReadAsync(Org, 42, 1, ct))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.NotFound()));
        var inbox = new OrganizationInbox(actor.Object, repository.Object);

        (await inbox.ListAsync(new(Org, null, 30), ct)).ShouldSucceed().Items.Should().BeEmpty();
        (await inbox.ListAsync(new(Org, null, 30), ct)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await inbox.MarkReadAsync(new(Org, "1"), ct)).ShouldFail().Code.Should().Be("NOTIFICATION_NOT_FOUND");
        repository.Verify(x => x.ListAsync(Org, 42, null, 30, ct), Times.Exactly(2));
        repository.VerifyAll();
    }

    [Fact]
    public async Task TransportAccessRejectsInvalidScopeAndChecksEffectiveGrantEveryTime()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var access = new OrganizationNotificationSubscriptionAccess(repository.Object);
        (await access.CheckScopeAsync(0, 42, ct)).ShouldFail().Code.Should().Be("ORGANIZATION_NOT_FOUND");
        (await access.CheckScopeAsync(Org, 0, ct)).ShouldFail().Code.Should().Be("ORGANIZATION_NOT_FOUND");
        repository.VerifyNoOtherCalls();
        repository.SetupSequence(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Success(true))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.Forbidden()));
        (await access.CheckScopeAsync(Org, 42, ct)).ShouldSucceed().Should().BeTrue();
        (await access.CheckScopeAsync(Org, 42, ct)).ShouldFail().Code.Should().Be("ORGANIZATION_FORBIDDEN");
        repository.Verify(x => x.CheckScopeAsync(Org, 42, ct), Times.Exactly(2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public async Task PageLimitEndpointsAreInclusive(int limit)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var page = new OrganizationNotificationPageDto([], null, "0");
        repository.Setup(x => x.ListAsync(Org, 42, null, limit, ct))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Success(page));
        var inbox = new OrganizationInbox(actor.Object, repository.Object);

        (await inbox.ListAsync(new(Org, null, limit), ct)).ShouldSucceed().Should().Be(page);
        repository.Verify(x => x.ListAsync(Org, 42, null, limit, ct), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AuthenticatedZeroActorCannotReadOrMarkNotifications()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(0);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var inbox = new OrganizationInbox(actor.Object, repository.Object);

        (await inbox.ListAsync(new(Org, null, 30), ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await inbox.MarkReadAsync(new(Org, "1"), ct)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HandlersPreserveScopeSignedActorTokenAndRepositoryDecisions()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var page = new OrganizationNotificationPageDto([], "9007199254740995", "0");
        repository.SetupSequence(x => x.ListAsync(Org, 42, long.MaxValue, 30, ct))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Success(page))
            .ReturnsAsync(Result<OrganizationNotificationPageDto>.Failure(OrganizationNotificationErrors.Forbidden()));
        repository.SetupSequence(x => x.MarkReadAsync(Org, 42, long.MaxValue, ct))
            .ReturnsAsync(Result<bool>.Success(false))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.NotFound()));
        var inbox = new OrganizationInbox(actor.Object, repository.Object);
        var list = new ListOrganizationNotificationsHandler(inbox);
        var mark = new MarkOrganizationNotificationReadHandler(inbox);

        (await list.Handle(new(Org, long.MaxValue.ToString(), 30), ct)).ShouldSucceed().Should().Be(page);
        (await list.Handle(new(Org, long.MaxValue.ToString(), 30), ct)).ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mark.Handle(new(Org, long.MaxValue.ToString()), ct)).ShouldSucceed().Should().BeFalse();
        (await mark.Handle(new(Org, long.MaxValue.ToString()), ct)).ShouldFail().Error.Code.Should().Be("NOTIFICATION_NOT_FOUND");
        repository.Verify(x => x.ListAsync(Org, 42, long.MaxValue, 30, ct), Times.Exactly(2));
        repository.Verify(x => x.MarkReadAsync(Org, 42, long.MaxValue, ct), Times.Exactly(2));
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReceiverTrustsOnlyDurablyReloadedScopeAndTreatsWakeAsBestEffort()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = Event();
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var wake = new Mock<INotificationWakePublisher>(MockBehavior.Strict);
        // Deliberately different recipient/org than the queued projection.
        repository.Setup(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 42)));
        wake.Setup(x => x.WakeAsync(Org, 42, It.Is<CancellationToken>(token => token.CanBeCanceled)))
            .ReturnsAsync(Result.Failure(OrganizationNotificationErrors.SourceInvalid()));
        var consumer = new LabNotificationOutboxConsumer(repository.Object, wake.Object, TimeProvider.System, NullLogger<LabNotificationOutboxConsumer>.Instance);

        (await consumer.ConsumeAsync(source, ct)).IsSuccess.Should().BeTrue();
        consumer.Name.Should().Be("lab-notifications");
        repository.VerifyAll();
        wake.VerifyAll();
    }

    [Fact]
    public async Task DuplicateSkipOrLostLeaseNeverWake()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = Event();
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var wake = new Mock<INotificationWakePublisher>(MockBehavior.Strict);
        repository.SetupSequence(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(false, null, null)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Failure(OrganizationNotificationErrors.LeaseLost()));
        var consumer = new LabNotificationOutboxConsumer(repository.Object, wake.Object, TimeProvider.System, NullLogger<LabNotificationOutboxConsumer>.Instance);

        (await consumer.ConsumeAsync(source, ct)).IsSuccess.Should().BeTrue();
        (await consumer.ConsumeAsync(source, ct)).ShouldFail().Code.Should().Be("LAB_OUTBOX_LEASE_LOST");
        wake.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidDurableEffectFailsClosedAndExceptionalWakeDoesNotRepeatCommittedEffect()
    {
        var ct = TestContext.Current.CancellationToken;
        var source = Event();
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        var wake = new Mock<INotificationWakePublisher>(MockBehavior.Strict);
        repository.SetupSequence(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(null!))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, null, null)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, null, 42)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, null)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, 0, 42)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 0)))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 42)));
        wake.Setup(x => x.WakeAsync(Org, 42, It.Is<CancellationToken>(token => token.CanBeCanceled))).ThrowsAsync(new IOException("Disposable transport fault"));
        var consumer = new LabNotificationOutboxConsumer(repository.Object, wake.Object, TimeProvider.System, NullLogger<LabNotificationOutboxConsumer>.Instance);

        (await consumer.ConsumeAsync(source, ct)).ShouldFail().Code.Should().Be("NOTIFICATION_SOURCE_INVALID");
        (await consumer.ConsumeAsync(source, ct)).ShouldFail().Code.Should().Be("NOTIFICATION_SOURCE_INVALID");
        for (var i = 0; i < 4; i++)
            (await consumer.ConsumeAsync(source, ct)).ShouldFail().Code.Should().Be("NOTIFICATION_SOURCE_INVALID");
        wake.VerifyNoOtherCalls();
        (await consumer.ConsumeAsync(source, ct)).IsSuccess.Should().BeTrue();
        wake.Verify(x => x.WakeAsync(Org, 42, It.Is<CancellationToken>(token => token.CanBeCanceled)), Times.Once);
    }

    [Fact]
    public async Task CancellationIsNotReportedAsSuccessfulDelivery()
    {
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        cancellation.Cancel();
        var source = Event();
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct))
            .ThrowsAsync(new OperationCanceledException(ct));
        var wake = new Mock<INotificationWakePublisher>(MockBehavior.Strict);
        var consumer = new LabNotificationOutboxConsumer(repository.Object, wake.Object, TimeProvider.System, NullLogger<LabNotificationOutboxConsumer>.Instance);

        Func<Task> consume = () => consumer.ConsumeAsync(source, ct);
        await consume.Should().ThrowAsync<OperationCanceledException>();
        wake.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InternalWakeDeadlineDoesNotRetryCommittedEffectAndCallerCancellationStillPropagates()
    {
        using var caller = new CancellationTokenSource();
        var ct = caller.Token;
        var source = Event();
        var repository = new Mock<IOrganizationNotificationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 42)));
        var wake = new Mock<INotificationWakePublisher>(MockBehavior.Strict);
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
        bool? cancelledBeforeDeadline = null;
        bool? cancelledAtDeadline = null;
        wake.Setup(x => x.WakeAsync(Org, 42, It.IsAny<CancellationToken>()))
            .Returns((long _, int _, CancellationToken token) =>
            {
                fakeTime.Advance(TimeSpan.FromSeconds(3) - TimeSpan.FromTicks(1));
                cancelledBeforeDeadline = token.IsCancellationRequested;
                fakeTime.Advance(TimeSpan.FromTicks(1));
                cancelledAtDeadline = token.IsCancellationRequested;
                return Task.FromCanceled<Result>(token);
            });
        var logger = new RecordingLogger<LabNotificationOutboxConsumer>();
        var consumer = new LabNotificationOutboxConsumer(repository.Object, wake.Object, fakeTime, logger);
        (await consumer.ConsumeAsync(source, ct)).IsSuccess.Should().BeTrue();
        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Level.Should().Be(LogLevel.Warning);
        logger.Entries[0].Exception.Should().BeNull();
        // Assert outside the receiver: production intentionally recovers a failed optional wake.
        cancelledBeforeDeadline.Should().BeFalse();
        cancelledAtDeadline.Should().BeTrue();
        caller.IsCancellationRequested.Should().BeFalse();

        wake.Setup(x => x.WakeAsync(Org, 42, It.IsAny<CancellationToken>()))
            .Returns((long _, int _, CancellationToken token) =>
            {
                caller.Cancel();
                return Task.FromCanceled<Result>(token);
            });
        Func<Task> cancelled = () => consumer.ConsumeAsync(source, ct);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        repository.Verify(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, ct), Times.Exactly(2));

        using var simultaneous = new CancellationTokenSource();
        repository.Setup(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, simultaneous.Token))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 42)));
        wake.Setup(x => x.WakeAsync(Org, 42, It.IsAny<CancellationToken>()))
            .Returns((long _, int _, CancellationToken token) =>
            {
                fakeTime.Advance(TimeSpan.FromSeconds(3));
                simultaneous.Cancel();
                return Task.FromCanceled<Result>(token);
            });
        Func<Task> bothCancelled = () => consumer.ConsumeAsync(source, simultaneous.Token);
        await bothCancelled.Should().ThrowAsync<OperationCanceledException>();
        repository.Verify(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, simultaneous.Token), Times.Once);

        using var completedWake = new CancellationTokenSource();
        repository.Setup(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, completedWake.Token))
            .ReturnsAsync(Result<NotificationConsumptionDto>.Success(new(true, Org, 42)));
        wake.Setup(x => x.WakeAsync(Org, 42, It.IsAny<CancellationToken>()))
            .Returns((long _, int _, CancellationToken _) =>
            {
                completedWake.Cancel();
                return Task.FromResult(Result.Success());
            });
        Func<Task> callerCancelledAfterWake = () => consumer.ConsumeAsync(source, completedWake.Token);
        await callerCancelledAfterWake.Should().ThrowAsync<OperationCanceledException>();
        repository.Verify(x => x.ConsumeRequestEventAsync(source.EventId, source.LeaseId, completedWake.Token), Times.Once);
    }

    private static LabRequestOutboxEvent Event() => new(Guid.NewGuid(), 7, 91, 92, 3,
        "lab-request.created", "draft", DateTimeOffset.UtcNow, Guid.NewGuid().ToString("N"),
        Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(2), 1);
}
