using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Features;

/// <summary>Request-scoped checks against the current actor, never a caller-supplied user id.</summary>
public sealed class OrganizationAccess(ICurrentUser currentUser, IOrganizationRepository repository)
    : IOrganizationAccess
{
    public Task<Result<List<OrganizationMembershipDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Task.FromResult(Result<List<OrganizationMembershipDto>>.Failure(CommonErrors.AuthRequired()));

        return repository.ListAsync(userId, cancellationToken);
    }

    public async Task<Result<long>> ResolveAsync(long? organizationId, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Result<long>.Failure(CommonErrors.AuthRequired());
        if (organizationId is not > 0)
            return Result<long>.Failure(OrganizationErrors.ScopeRequired());

        var membership = await repository.HasMembershipAsync(userId, organizationId.Value, cancellationToken);
        return membership.Match(
            active => active ? Result<long>.Success(organizationId.Value) : Result<long>.Failure(OrganizationErrors.NotAvailable()),
            error => Result<long>.Failure(error));
    }
}
