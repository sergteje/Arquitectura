using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Features;

/// <summary>Request-scoped checks against the current actor, never a caller-supplied user id.</summary>
public sealed class OrganizationAccess(ICurrentUser currentUser, IOrganizationRepository repository)
    : IOrganizationAccess
{
    public Task<Result<List<OrganizationMembershipDto>>> ListAsync(CancellationToken cancellationToken) =>
        Actor().Match(user => repository.ListAsync(user, cancellationToken),
            error => Task.FromResult(Result<List<OrganizationMembershipDto>>.Failure(error)));

    public Task<Result<long>> ResolveAsync(long? organizationId, CancellationToken cancellationToken) =>
        Actor().Ensure(_ => organizationId is > 0, () => OrganizationErrors.ScopeRequired())
            .Match(async user => (await repository.HasMembershipAsync(user, organizationId!.Value, cancellationToken))
                .Ensure(active => active, () => OrganizationErrors.NotAvailable())
                .Map(_ => organizationId.Value), error => Task.FromResult(Result<long>.Failure(error)));

    private Result<int> Actor() => currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId > 0
        ? Result<int>.Success(userId) : Result<int>.Failure(CommonErrors.AuthRequired());
}
