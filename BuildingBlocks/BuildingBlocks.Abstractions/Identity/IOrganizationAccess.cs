using ResulTus;

namespace BuildingBlocks.Abstractions.Identity;

/// <summary>Resolves an explicit organization against the authenticated current user.</summary>
/// <remarks>Every invocation checks current membership. Success is not a reusable grant;
/// operations modifying organization-owned data must enforce authorization atomically at persistence.</remarks>
public interface IOrganizationAccess
{
    Task<Result<long>> ResolveAsync(long? organizationId, CancellationToken cancellationToken);
}
