using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using FluentAssertions;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class OrganizationAccessTests
{
    private static ICurrentUser Actor(bool authenticated, int? id)
    {
        var mock = new Mock<ICurrentUser>();
        mock.SetupGet(x => x.IsAuthenticated).Returns(authenticated);
        mock.SetupGet(x => x.UserId).Returns(id);
        return mock.Object;
    }

    [Theory]
    [InlineData(false, 42)]
    [InlineData(true, null)]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    public async Task UnauthenticatedOrInvalidActorNeverQueriesMembership(bool authenticated, int? id)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        var access = new OrganizationAccess(Actor(authenticated, id), repository.Object);
        (await access.ResolveAsync(10, token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        (await access.ListAsync(token)).ShouldFail().Code.Should().Be("AUTH_REQUIRED");
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task MissingOrInvalidScopeNeverQueriesMembership(long? scope)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        var access = new OrganizationAccess(Actor(true, 42), repository.Object);
        (await access.ResolveAsync(scope, token)).ShouldFail().Code.Should().Be("ORGANIZATION_SCOPE_REQUIRED");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ResolvesFullBigintAndRechecksMembershipOnEveryInvocation()
    {
        var token = TestContext.Current.CancellationToken;
        const long organization = 9007199254740993L;
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        repository.SetupSequence(x => x.HasMembershipAsync(42, organization, token))
            .ReturnsAsync(Result<bool>.Success(true))
            .ReturnsAsync(Result<bool>.Success(false));
        var access = new OrganizationAccess(Actor(true, 42), repository.Object);
        var handler = new ResolveOrganizationContextQueryHandler(access);

        (await handler.Handle(new(organization), token)).ShouldSucceed().OrganizationId.Should().Be("9007199254740993");
        var denied = (await handler.Handle(new(organization), token)).ShouldFail().Error;
        denied.Type.Should().Be(ErrorType.NotFound);
        denied.Code.Should().Be("ORGANIZATION_NOT_FOUND");
        repository.Verify(x => x.HasMembershipAsync(42, organization, token), Times.Exactly(2));
    }

    [Fact]
    public async Task RepositoryFailureCannotBecomeAnOrganizationGrant()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.HasMembershipAsync(42, 10, token))
            .ReturnsAsync(Result<bool>.Failure(CommonErrors.DatabaseUnavailable()));
        repository.Setup(x => x.ListAsync(42, token))
            .ReturnsAsync(Result<List<OrganizationMembershipDto>>.Failure(CommonErrors.DatabaseUnavailable()));
        var access = new OrganizationAccess(Actor(true, 42), repository.Object);

        (await new ResolveOrganizationContextQueryHandler(access).Handle(new(10), token))
            .ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
        (await new ListMyOrganizationsQueryHandler(access).Handle(new(), token))
            .ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
        repository.VerifyAll();
    }

    [Fact]
    public async Task ListUsesOnlyCurrentActorAndDoesNotInferMembership()
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IOrganizationRepository>(MockBehavior.Strict);
        repository.Setup(x => x.ListAsync(42, token))
            .ReturnsAsync(Result<List<OrganizationMembershipDto>>.Success([]));
        var access = new OrganizationAccess(Actor(true, 42), repository.Object);
        (await new ListMyOrganizationsQueryHandler(access).Handle(new(), token))
            .ShouldSucceed().Should().BeEmpty();
        repository.VerifyAll();
    }
}
