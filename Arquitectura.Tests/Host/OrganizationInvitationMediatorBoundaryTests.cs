using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationInvitationMediatorBoundaryTests
{
    [Fact]
    public async Task ConcreteGeneratedDispatchPreservesSignedActorAndInvitationDenials()
    {
        const long org = 9007199254740993L;
        var ct = TestContext.Current.CancellationToken;
        var actor = new Mock<ICurrentUser>();
        actor.SetupGet(x => x.IsAuthenticated).Returns(false);
        actor.SetupGet(x => x.UserId).Returns(42);
        var repository = new Mock<IOrganizationInvitationRepository>(MockBehavior.Strict);
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrentUser>();
                services.RemoveAll<IOrganizationInvitationRepository>();
                services.AddScoped(_ => actor.Object);
                services.AddScoped(_ => repository.Object);
            });
        });
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        var secret = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var digest = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("organization-invitation:v1:" + secret));

        // Handler guards must be identical when a future application service uses the concrete
        // generated dispatch overload rather than the application's response-only ISender.
        (await mediator.Send<ListOrganizationInvitationsQuery, Result<List<OrganizationInvitationDto>, RequestError>>(new(org), ct))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<IssueOrganizationInvitationCommand, Result<OrganizationInvitationIssuedDto, RequestError>>(new(org, new(43, ["1"])), ct))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<AcceptOrganizationInvitationCommand, Result<OrganizationContextDto, RequestError>>(new(org, new(secret)), ct))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        (await mediator.Send<RevokeOrganizationInvitationCommand, Result<bool, RequestError>>(new(org, "1"), ct))
            .ShouldFail().Error.Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyNoOtherCalls();

        actor.SetupGet(x => x.IsAuthenticated).Returns(true);
        (await mediator.Send<ListOrganizationInvitationsQuery, Result<List<OrganizationInvitationDto>, RequestError>>(new(0), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        (await mediator.Send<IssueOrganizationInvitationCommand, Result<OrganizationInvitationIssuedDto, RequestError>>(new(org, new(42, [])), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        (await mediator.Send<AcceptOrganizationInvitationCommand, Result<OrganizationContextDto, RequestError>>(new(org, new("not-a-token")), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        (await mediator.Send<RevokeOrganizationInvitationCommand, Result<bool, RequestError>>(new(org, "01"), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_INVITATION_INVALID");
        repository.VerifyNoOtherCalls();

        repository.Setup(x => x.ListInvitationsAsync(org, 42, ct))
            .ReturnsAsync(Result<List<OrganizationInvitationDto>>.Failure(OrganizationErrors.Forbidden()));
        repository.Setup(x => x.IssueInvitationAsync(org, 42, 43, It.Is<List<string?>>(ids => ids.SequenceEqual(new[] { "1" })),
                It.Is<byte[]>(hash => hash.Length == 32), ct))
            .ReturnsAsync(Result<OrganizationInvitationReceiptDto>.Failure(OrganizationErrors.Forbidden()));
        repository.Setup(x => x.AcceptInvitationAsync(org, 42,
                It.Is<byte[]>(hash => hash.SequenceEqual(digest)), ct))
            .ReturnsAsync(Result<OrganizationContextDto>.Failure(OrganizationErrors.InvitationNotAvailable()));
        repository.Setup(x => x.RevokeInvitationAsync(org, 42, 1, ct))
            .ReturnsAsync(Result<bool>.Failure(OrganizationErrors.InvitationNotAvailable()));

        (await mediator.Send<ListOrganizationInvitationsQuery, Result<List<OrganizationInvitationDto>, RequestError>>(new(org), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<IssueOrganizationInvitationCommand, Result<OrganizationInvitationIssuedDto, RequestError>>(new(org, new(43, ["1"])), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_FORBIDDEN");
        (await mediator.Send<AcceptOrganizationInvitationCommand, Result<OrganizationContextDto, RequestError>>(new(org, new(secret)), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_INVITATION_NOT_FOUND");
        (await mediator.Send<RevokeOrganizationInvitationCommand, Result<bool, RequestError>>(new(org, "1"), ct))
            .ShouldFail().Error.Code.Should().Be("ORGANIZATION_INVITATION_NOT_FOUND");
        repository.VerifyAll();
    }
}
