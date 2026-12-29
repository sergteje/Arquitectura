using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Modules.Notifications.Api;
using Modules.Notifications.Errors;
using Modules.Notifications.Contracts;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationNotificationTransportTests
{
    private const long Org = 9007199254740993L;

    [Fact]
    public async Task SwitchDropsOldSubscriptionBeforeRecheckingNewSignedScopeAndNeverJoinsOnDenial()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        var sequence = new MockSequence();
        repository.InSequence(sequence).Setup(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Success(true));
        groups.InSequence(sequence).Setup(x => x.AddToGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .Returns(Task.CompletedTask);
        groups.InSequence(sequence).Setup(x => x.RemoveFromGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .Returns(Task.CompletedTask);
        repository.InSequence(sequence).Setup(x => x.CheckScopeAsync(Org + 1, 42, ct))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.Forbidden()));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        var accepted = await hub.Subscribe(Org.ToString());
        accepted.Ok.Should().BeTrue();
        context.Object.Items.Should().ContainSingle();
        var denied = await hub.Subscribe((Org + 1).ToString());
        denied.Ok.Should().BeFalse();
        denied.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        context.Object.Items.Should().BeEmpty();
        await hub.Unsubscribe();
        repository.VerifyAll();
        groups.VerifyAll();
    }

    [Fact]
    public async Task MissingPrincipalCannotSubscribeAndMalformedBigintNeverReachesSql()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        context.SetupGet(x => x.User).Returns(new ClaimsPrincipal(new ClaimsIdentity()));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };
        var unauthenticated = await hub.Subscribe(Org.ToString());
        unauthenticated.Ok.Should().BeFalse();
        unauthenticated.Code.Should().Be("AUTH_REQUIRED");
        context.SetupGet(x => x.User).Returns(Principal());
        foreach (var invalid in new[] { "0", "01", "9223372036854775808", "7.0", " 7" })
        {
            var denied = await hub.Subscribe(invalid);
            denied.Ok.Should().BeFalse();
            denied.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        }
        repository.VerifyNoOtherCalls();
        groups.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AmbiguousTransportJoinFailureAbortsConnection()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        repository.Setup(x => x.CheckScopeAsync(Org, 42, ct)).ReturnsAsync(Result<bool>.Success(true));
        groups.Setup(x => x.AddToGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .ThrowsAsync(new IOException("Disposable transport fault"));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        Func<Task> subscribe = () => hub.Subscribe(Org.ToString());
        await subscribe.Should().ThrowAsync<IOException>();
        context.Verify(x => x.Abort(), Times.Once);
    }

    [Fact]
    public async Task FailedGroupRemovalAbortsInsteadOfGrantingASecondScope()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        repository.Setup(x => x.CheckScopeAsync(Org, 42, ct)).ReturnsAsync(Result<bool>.Success(true));
        groups.Setup(x => x.AddToGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .Returns(Task.CompletedTask);
        groups.Setup(x => x.RemoveFromGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .ThrowsAsync(new IOException("Disposable removal fault"));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };
        (await hub.Subscribe(Org.ToString())).Ok.Should().BeTrue();
        Func<Task> switchScope = () => hub.Subscribe((Org+1).ToString());
        await switchScope.Should().ThrowAsync<IOException>();
        context.Verify(x => x.Abort(), Times.Once);
        repository.Verify(x => x.CheckScopeAsync(Org, 42, ct), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PublisherNeverSendsOnUnavailableOrFalseCurrentGrant()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        repository.SetupSequence(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Failure(BuildingBlocks.Abstractions.Errors.CommonErrors.DatabaseUnavailable()))
            .ReturnsAsync(Result<bool>.Success(false))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.OrganizationNotAvailable()))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.NotFound()));
        var hub = new Mock<IHubContext<OrganizationNotificationsHub>>(MockBehavior.Strict);
        var publisher = new HubNotificationWakePublisher(repository.Object, hub.Object);
        (await publisher.WakeAsync(Org, 42, ct)).ShouldFail().Code.Should().Be("DATABASE_UNAVAILABLE");
        (await publisher.WakeAsync(Org, 42, ct)).IsSuccess.Should().BeTrue();
        (await publisher.WakeAsync(Org, 42, ct)).IsSuccess.Should().BeTrue(); // revoked organization
        (await publisher.WakeAsync(Org, 42, ct)).ShouldFail().Code.Should().Be("NOTIFICATION_NOT_FOUND");
        hub.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PublisherChecksFreshRecipientGrantAndSendsOnlyGenericZeroArgumentHint()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        repository.SetupSequence(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Success(true))
            .ReturnsAsync(Result<bool>.Failure(OrganizationNotificationErrors.Forbidden()));
        var proxy = new Mock<IClientProxy>(MockBehavior.Strict);
        proxy.Setup(x => x.SendCoreAsync("InboxChanged", It.Is<object?[]>(args => args.Length == 0), ct))
            .Returns(Task.CompletedTask);
        var clients = new Mock<IHubClients>(MockBehavior.Strict);
        clients.Setup(x => x.Group($"organization-inbox:{Org}:42")).Returns(proxy.Object);
        var hub = new Mock<IHubContext<OrganizationNotificationsHub>>(MockBehavior.Strict);
        hub.SetupGet(x => x.Clients).Returns(clients.Object);
        var publisher = new HubNotificationWakePublisher(repository.Object, hub.Object);

        (await publisher.WakeAsync(Org, 42, ct)).IsSuccess.Should().BeTrue();
        (await publisher.WakeAsync(Org, 42, ct)).IsSuccess.Should().BeTrue(); // revocation suppresses hint, not durable effect
        clients.Verify(x => x.Group($"organization-inbox:{Org}:42"), Times.Once);
        proxy.Verify(x => x.SendCoreAsync("InboxChanged", It.Is<object?[]>(args => args.Length == 0), ct), Times.Once);
        repository.Verify(x => x.CheckScopeAsync(Org, 42, ct), Times.Exactly(2));
    }


    [Fact]
    public async Task SignedNameIdentifierFallbackSubscribesToTheActorScopedGroup()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        context.SetupGet(x => x.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "43")], "Bearer")));
        repository.Setup(x => x.CheckScopeAsync(Org, 43, ct))
            .ReturnsAsync(Result<bool>.Success(true));
        groups.Setup(x => x.AddToGroupAsync("fixture-connection", $"organization-inbox:{Org}:43", ct))
            .Returns(Task.CompletedTask);
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        var accepted = await hub.Subscribe(Org.ToString());
        accepted.Ok.Should().BeTrue();
        accepted.Code.Should().BeNull();
        context.Object.Items.Should().ContainSingle();
        repository.VerifyAll();
        groups.VerifyAll();
    }

    [Fact]
    public async Task SignedSubTakesPrecedenceOverConflictingNameIdentifier()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        context.SetupGet(x => x.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "42"), new Claim(ClaimTypes.NameIdentifier, "99")], "Bearer")));
        repository.Setup(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Success(true));
        groups.Setup(x => x.AddToGroupAsync("fixture-connection", $"organization-inbox:{Org}:42", ct))
            .Returns(Task.CompletedTask);
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        var accepted = await hub.Subscribe(Org.ToString());
        accepted.Ok.Should().BeTrue();
        accepted.Code.Should().BeNull();
        repository.VerifyAll();
        groups.VerifyAll();
    }

    [Fact]
    public async Task AuthenticatedZeroActorDoesNotFallBackOrReachAccessService()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        context.SetupGet(x => x.User).Returns(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("sub", "0"), new Claim(ClaimTypes.NameIdentifier, "42")], "Bearer")));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        var denied = await hub.Subscribe(Org.ToString());
        denied.Ok.Should().BeFalse();
        denied.Code.Should().Be("AUTH_REQUIRED");
        context.Object.Items.Should().BeEmpty();
        repository.VerifyNoOtherCalls();
        groups.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SuccessfulFalseGrantNeverJoinsAndReturnsStableForbiddenCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationNotificationSubscriptionAccess>(MockBehavior.Strict);
        var groups = new Mock<IGroupManager>(MockBehavior.Strict);
        var context = Caller(ct);
        repository.Setup(x => x.CheckScopeAsync(Org, 42, ct))
            .ReturnsAsync(Result<bool>.Success(false));
        using var hub = new OrganizationNotificationsHub(repository.Object) { Context = context.Object, Groups = groups.Object };

        var denied = await hub.Subscribe(Org.ToString());
        denied.Ok.Should().BeFalse();
        denied.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        context.Object.Items.Should().BeEmpty();
        repository.Verify(x => x.CheckScopeAsync(Org, 42, ct), Times.Once);
        repository.VerifyNoOtherCalls();
        groups.VerifyNoOtherCalls();
    }

    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([new Claim("sub", "42")], "Bearer"));

    private static Mock<HubCallerContext> Caller(CancellationToken ct)
    {
        var context = new Mock<HubCallerContext>();
        context.SetupGet(x => x.User).Returns(Principal());
        context.SetupGet(x => x.ConnectionId).Returns("fixture-connection");
        context.SetupGet(x => x.ConnectionAborted).Returns(ct);
        context.SetupGet(x => x.Items).Returns(new Dictionary<object, object?>());
        return context;
    }
}
