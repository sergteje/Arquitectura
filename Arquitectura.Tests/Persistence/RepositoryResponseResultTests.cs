using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Modules.Notifications.Infrastructure.Persistence;
using Modules.Organizations.Infrastructure.Persistence;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Persistence;

// A malformed result from Dapper is an unexpected database contract failure, not
// a rejected user request. Explicitly detected failures must not fabricate exceptions.
public sealed class RepositoryResponseResultTests
{
    private const string PayloadMarker = "response-content-not-for-logs";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static WorkContextOperation ReadContext => new("read", null, null, null, null, null,
        null, null, null, null, null, null);

    [Theory]
    [InlineData(99, PayloadMarker, "DATABASE_ERROR", "UnknownStatus")]
    [InlineData(2, PayloadMarker, "ORGANIZATION_FORBIDDEN", null)]
    [InlineData(0, null, "DATABASE_ERROR", "MissingPayload")]
    [InlineData(0, "null", "DATABASE_ERROR", "InvalidPayload")]
    [InlineData(0, """{"items":[null],"nextBeforeId":null,"unreadCount":"0"}""", "DATABASE_ERROR", "InvalidPayload")]
    public async Task InboxContractFailuresAreRedactedResults(int status, string? payload, string code, string? reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<OrganizationNotificationRepository>();
        var repository = new OrganizationNotificationRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.ListAsync(10, 42, null, 30, Token), logger.Entries, code, reason);
    }

    [Theory]
    [InlineData(99, PayloadMarker, "DATABASE_ERROR", "UnknownStatus")]
    [InlineData(2, PayloadMarker, "ORGANIZATION_FORBIDDEN", null)]
    [InlineData(0, null, "DATABASE_ERROR", "MissingPayload")]
    [InlineData(0, "null", "DATABASE_ERROR", "InvalidPayload")]
    [InlineData(0, "[null]", "DATABASE_ERROR", "InvalidPayload")]
    public async Task RbacContractFailuresNeverReturnPhantomGrants(int status, string? payload, string code, string? reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<OrganizationRbacRepository>();
        var repository = new OrganizationRbacRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.PermissionsAsync(10, 42, Token), logger.Entries, code, reason);
        if (reason is not null)
            logger.Entries.Should().ContainSingle().Which.Message.Should().Contain("organization RBAC database response was invalid");
    }

    [Theory]
    [InlineData(99, PayloadMarker, "UnknownStatus")]
    [InlineData(0, null, "MissingPayload")]
    [InlineData(0, "null", "InvalidPayload")]
    [InlineData(0, "[null]", "InvalidPayload")]
    public async Task InvitationContractFailuresDoNotExposePayloads(int status, string? payload, string reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<OrganizationRbacRepository>();
        var repository = new OrganizationRbacRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.ListInvitationsAsync(10, 42, Token), logger.Entries, "DATABASE_ERROR", reason);
        logger.Entries.Single().Message.Should().Contain("organization invitation database response was invalid");
    }

    [Fact]
    public async Task InvitationAndInboxParserExceptionsRemainRedacted()
    {
        using var invitationFixture = new LabRequestSqlFixture(0, PayloadMarker);
        var invitationLogger = new ContractLogger<OrganizationRbacRepository>();
        var invitations = new OrganizationRbacRepository(invitationFixture.ConnectionFactory, invitationLogger);
        var hash = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var invitation = await invitations.IssueInvitationAsync(10, 42, 43, [], hash, Token);
        AssertUnexpected(invitation);
        var invitationLog = invitationLogger.Entries.Should().ContainSingle().Which;
        invitationLog.Exception.Should().BeNull();
        invitationLog.Message.Should().Contain("DATABASE_ERROR").And.Contain("Json")
            .And.NotContain(PayloadMarker).And.NotContain(Convert.ToHexString(hash));

        using var inboxFixture = new LabRequestSqlFixture(0, PayloadMarker);
        var inboxLogger = new ContractLogger<OrganizationNotificationRepository>();
        var inbox = new OrganizationNotificationRepository(inboxFixture.ConnectionFactory, inboxLogger);
        AssertUnexpected(await inbox.ListAsync(10, 42, null, 30, Token));
        var inboxLog = inboxLogger.Entries.Should().ContainSingle().Which;
        inboxLog.Exception.Should().BeNull();
        inboxLog.Message.Should().Contain("DATABASE_ERROR").And.Contain("Json").And.NotContain(PayloadMarker);
    }

    [Theory]
    [InlineData(99, PayloadMarker, "DATABASE_ERROR", "UnknownStatus")]
    [InlineData(2, PayloadMarker, "ORGANIZATION_FORBIDDEN", null)]
    [InlineData(0, null, "DATABASE_ERROR", "MissingPayload")]
    [InlineData(0, "null", "DATABASE_ERROR", "InvalidPayload")]
    [InlineData(0, """{"fiscalYearId":"12","prefix":"LAB","lastIssued":1,"version":"1020304050607080"}""", "DATABASE_ERROR", "InvalidPayload")]
    public async Task SeriesContractFailuresKeepDatabaseClassification(int status, string? payload, string code, string? reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<DocumentSeriesRepository>();
        var repository = new DocumentSeriesRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.ReadAsync(10, 42, 11, Token), logger.Entries, code, reason);
    }

    [Theory]
    [InlineData(99, PayloadMarker, "DATABASE_ERROR", "UnknownStatus")]
    [InlineData(2, PayloadMarker, "ORGANIZATION_FORBIDDEN", null)]
    [InlineData(0, null, "DATABASE_ERROR", "MissingPayload")]
    [InlineData(0, "null", "DATABASE_ERROR", "InvalidPayload")]
    [InlineData(0, """{"branchId":null,"importEnabled":true,"defaultPageSize":20,"effectiveImportEnabled":false,"effectiveDefaultPageSize":20,"version":"1122334455667788"}""", "DATABASE_ERROR", "InvalidPayload")]
    public async Task SettingsContractFailuresKeepDatabaseClassification(int status, string? payload, string code, string? reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<OrganizationSettingsRepository>();
        var repository = new OrganizationSettingsRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.ReadAsync(10, 42, null, Token), logger.Entries, code, reason);
    }

    [Theory]
    [InlineData(99, PayloadMarker, "DATABASE_ERROR", "UnknownStatus")]
    [InlineData(2, PayloadMarker, "ORGANIZATION_FORBIDDEN", null)]
    [InlineData(0, null, "DATABASE_ERROR", "MissingPayload")]
    [InlineData(0, "null", "DATABASE_ERROR", "InvalidPayload")]
    public async Task WorkContextContractFailuresKeepDatabaseClassification(int status, string? payload, string code, string? reason)
    {
        using var fixture = new LabRequestSqlFixture(status, payload);
        var logger = new ContractLogger<WorkContextRepository>();
        var repository = new WorkContextRepository(fixture.ConnectionFactory, logger);
        AssertResponse(await repository.ExecuteAsync(10, 42, ReadContext, Token), logger.Entries, code, reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GenuineCancellationRemainsExceptionalAcrossAllRepositories(bool preCancelled)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var factory = new Mock<IDbConnectionFactory>(MockBehavior.Strict);
        if (preCancelled)
            caller.Cancel();
        else
            factory.Setup(x => x.CreateConnection()).Throws(new OperationCanceledException(caller.Token));

        var inboxLog = new ContractLogger<OrganizationNotificationRepository>();
        var rbacLog = new ContractLogger<OrganizationRbacRepository>();
        var seriesLog = new ContractLogger<DocumentSeriesRepository>();
        var settingsLog = new ContractLogger<OrganizationSettingsRepository>();
        var contextLog = new ContractLogger<WorkContextRepository>();
        var operations = new Func<Task>[]
        {
            () => new OrganizationNotificationRepository(factory.Object, inboxLog).ListAsync(10, 42, null, 30, caller.Token),
            () => new OrganizationRbacRepository(factory.Object, rbacLog).PermissionsAsync(10, 42, caller.Token),
            () => new OrganizationRbacRepository(factory.Object, rbacLog).ListInvitationsAsync(10, 42, caller.Token),
            () => new DocumentSeriesRepository(factory.Object, seriesLog).ReadAsync(10, 42, 11, caller.Token),
            () => new OrganizationSettingsRepository(factory.Object, settingsLog).ReadAsync(10, 42, null, caller.Token),
            () => new WorkContextRepository(factory.Object, contextLog).ExecuteAsync(10, 42, ReadContext, caller.Token)
        };

        foreach (var operation in operations)
            (await Assert.ThrowsAnyAsync<OperationCanceledException>(operation)).CancellationToken.Should().Be(caller.Token);

        factory.Verify(x => x.CreateConnection(), preCancelled ? Times.Never() : Times.Exactly(operations.Length));
        inboxLog.Entries.Concat(rbacLog.Entries).Concat(seriesLog.Entries).Concat(settingsLog.Entries)
            .Concat(contextLog.Entries).Should().BeEmpty();
    }

    [Fact]
    public async Task OperationalFailuresKeepDiagnosticContextWithoutTurningIntoFalseSuccess()
    {
        var factory = new ThrowingConnectionFactory(); // Cannot create a real connection.
        var rbacLog = new ContractLogger<OrganizationRbacRepository>();
        var membershipLog = new ContractLogger<OrganizationRepository>();
        var seriesLog = new ContractLogger<DocumentSeriesRepository>();
        var settingsLog = new ContractLogger<OrganizationSettingsRepository>();
        var contextLog = new ContractLogger<WorkContextRepository>();
        var rbac = new OrganizationRbacRepository(factory, rbacLog);
        AssertUnexpected(await rbac.PermissionsAsync(10, 42, Token));
        AssertUnexpected(await new OrganizationRepository(factory, membershipLog).HasMembershipAsync(42, 10, Token));
        AssertUnexpected(await new DocumentSeriesRepository(factory, seriesLog).ReadAsync(10, 42, 11, Token));
        AssertUnexpected(await new OrganizationSettingsRepository(factory, settingsLog).ReadAsync(10, 42, null, Token));
        AssertUnexpected(await new WorkContextRepository(factory, contextLog).ExecuteAsync(10, 42, ReadContext, Token));

        AssertOperationalLog(rbacLog.Entries, "organization RBAC database operation failed");
        AssertOperationalLog(membershipLog.Entries, "organization database operation failed");
        AssertOperationalLog(seriesLog.Entries, "Document series operation failed");
        AssertOperationalLog(settingsLog.Entries, "Organization settings operation failed for 10");
        AssertOperationalLog(contextLog.Entries, "Work context persistence failed");
    }

    private static void AssertOperationalLog(IReadOnlyList<Logged> entries, string diagnosis)
    {
        var log = entries.Should().ContainSingle().Which;
        log.Level.Should().Be(LogLevel.Error);
        log.Exception.Should().BeOfType<InvalidOperationException>();
        log.Message.Should().Contain(diagnosis);
    }

    private static void AssertResponse<T>(Result<T> result, IReadOnlyList<Logged> entries, string code, string? reason)
    {
        result.TryGetError(out var error).Should().BeTrue();
        error.Code.Should().Be(code);
        if (reason is null)
        {
            entries.Should().BeEmpty();
            return;
        }

        AssertUnexpected(result);
        var log = entries.Should().ContainSingle().Which;
        log.Level.Should().Be(LogLevel.Error);
        log.Exception.Should().BeNull();
        log.Message.Should().Contain(code).And.Contain(reason).And.NotContain(PayloadMarker);
    }

    private static void AssertUnexpected<T>(Result<T> result)
    {
        result.TryGetError(out var error).Should().BeTrue();
        error.Code.Should().Be("DATABASE_ERROR");
        error.Type.Should().Be(ErrorType.Unexpected);
        ResultStatus.Map(error).Should().Be(500);
        error.Message.Should().NotContain(PayloadMarker);
    }

    private sealed record Logged(LogLevel Level, string Message, Exception? Exception);

    private sealed class ContractLogger<T> : ILogger<T>
    {
        public List<Logged> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Add(new(logLevel, formatter(state, exception), exception));
    }
}
