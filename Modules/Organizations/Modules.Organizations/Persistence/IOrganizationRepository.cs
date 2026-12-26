using ResulTus;
using Modules.Organizations.Contracts;

namespace Modules.Organizations.Persistence;

public interface IOrganizationRepository
{
    Task<Result<List<OrganizationMembershipDto>>> ListAsync(int userId, CancellationToken cancellationToken);
    Task<Result<bool>> HasMembershipAsync(int userId, long organizationId, CancellationToken cancellationToken);
}
