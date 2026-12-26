using FluentAssertions;
using Modules.Notifications.Infrastructure.Persistence;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Persistence;

public sealed class OrganizationNotificationRepositoryTests
{
    [Theory]
    [InlineData(1, "ORGANIZATION_NOT_FOUND")]
    [InlineData(2, "ORGANIZATION_FORBIDDEN")]
    [InlineData(3, "NOTIFICATION_NOT_FOUND")]
    [InlineData(4, "NOTIFICATION_INVALID")]
    [InlineData(6, "LAB_OUTBOX_LEASE_LOST")]
    [InlineData(7, "NOTIFICATION_SOURCE_INVALID")]
    [InlineData(99, "DATABASE_ERROR")]
    public async Task MapsAuthoritativeProcedureStatusToTypedResult(int status, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        using var fixture = new LabRequestSqlFixture(status, null);
        var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
        (await repository.MarkReadAsync(10, 42, 1, ct)).ShouldFail().Code.Should().Be(code);
        fixture.AssertCommand("dbo.sp_OrganizationNotifications_MarkRead", 10, 42);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("invalid JSON")]
    [InlineData("""{"nextBeforeId":null,"unreadCount":"0"}""")]
    [InlineData("""{"items":null,"nextBeforeId":null,"unreadCount":"0"}""")]
    [InlineData("""{"items":[null],"nextBeforeId":null,"unreadCount":"0"}""")]
    public async Task InvalidPersistencePageDoesNotLookLikeSuccessfulEmptyInbox(string? payload)
    {
        var ct = TestContext.Current.CancellationToken;
        using var fixture = new LabRequestSqlFixture(0, payload);
        var logger = new RecordingLogger<OrganizationNotificationRepository>();
        var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, logger);
        (await repository.ListAsync(10, 42, null, 30, ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().ContainSingle().Which.Exception.Should().BeNull();
    }

    [Fact]
    public async Task ExplicitBigIntPageAndExactEventLeaseRoundTripWithoutTrustingProjection()
    {
        const long org = 9007199254740993L;
        const string id = "9223372036854775807";
        var ct = TestContext.Current.CancellationToken;
        using (var fixture = new LabRequestSqlFixture(0, $$"""{"items":[{"notificationId":"{{id}}","requestId":"9007199254740995","kindCode":"lab-request.created","occurredAtUtc":"2026-12-26T04:00:00Z","isRead":false}],"nextBeforeId":null,"unreadCount":"1"}"""))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            var page = (await repository.ListAsync(org, 42, long.MaxValue, 30, ct)).ShouldSucceed();
            page.Items.Single().NotificationId.Should().Be(id);
            page.UnreadCount.Should().Be("1");
            fixture.AssertCommand("dbo.sp_OrganizationNotifications_Read", org, 42);
            fixture.Value("BeforeId").Should().Be(long.MaxValue);
            fixture.Value("Limit").Should().Be(30);
        }
        var eventId = Guid.NewGuid();
        var leaseId = Guid.NewGuid();
        using (var fixture = new LabRequestSqlFixture(0, """{"created":true,"organizationId":9007199254740993,"recipientUserId":42}"""))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            var effect = (await repository.ConsumeRequestEventAsync(eventId, leaseId, ct)).ShouldSucceed();
            effect.Created.Should().BeTrue();
            effect.OrganizationId.Should().Be(org);
            effect.RecipientUserId.Should().Be(42);
            fixture.Value("EventId").Should().Be(eventId);
            fixture.Value("LeaseId").Should().Be(leaseId);
            using var command = fixture.Connection.CreateCommand();
            command.CommandText.Should().Be("dbo.sp_OrganizationNotifications_ConsumeRequestEvent");
            command.Parameters.Count.Should().Be(2);
        }
        using (var fixture = new LabRequestSqlFixture(0, """{"created":false}"""))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            var skipped = (await repository.ConsumeRequestEventAsync(eventId, leaseId, ct)).ShouldSucceed();
            skipped.Created.Should().BeFalse();
            skipped.OrganizationId.Should().BeNull();
            skipped.RecipientUserId.Should().BeNull();
        }
        using (var fixture = new LabRequestSqlFixture(0, """{"items":[],"nextBeforeId":null,"unreadCount":"0"}"""))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            (await repository.ListAsync(org, 42, null, 30, ct)).ShouldSucceed().Items.Should().BeEmpty();
        }
        using (var fixture = new LabRequestSqlFixture(0, "true"))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            (await repository.CheckScopeAsync(org, 42, ct)).ShouldSucceed().Should().BeTrue();
            fixture.AssertCommand("dbo.sp_OrganizationNotifications_CheckScope", org, 42);
        }
        using (var fixture = new LabRequestSqlFixture(0, "true"))
        {
            var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, new RecordingLogger<OrganizationNotificationRepository>());
            (await repository.MarkReadAsync(org, 42, long.MaxValue, ct)).ShouldSucceed().Should().BeTrue();
            fixture.AssertCommand("dbo.sp_OrganizationNotifications_MarkRead", org, 42);
            fixture.Value("NotificationId").Should().Be(long.MaxValue);
        }
    }

    [Fact]
    public async Task InfrastructureFailureIsSanitizedAndCancellationPropagates()
    {
        var ct = TestContext.Current.CancellationToken;
        var logger = new RecordingLogger<OrganizationNotificationRepository>();
        var failed = new OrganizationNotificationRepository(new ThrowingConnectionFactory(), logger);
        (await failed.CheckScopeAsync(10, 42, ct)).ShouldFail().Code.Should().Be("DATABASE_ERROR");
        logger.Entries.Should().ContainSingle().Which.Exception.Should().BeNull();
        var cancelledLogger = new RecordingLogger<OrganizationNotificationRepository>();
        var cancelled = new OrganizationNotificationRepository(new CancellingConnectionFactory(), cancelledLogger);
        var attempt = () => cancelled.ListAsync(10, 42, null, 30, ct);
        await attempt.Should().ThrowAsync<OperationCanceledException>();
        cancelledLogger.Entries.Should().BeEmpty();
    }
}
