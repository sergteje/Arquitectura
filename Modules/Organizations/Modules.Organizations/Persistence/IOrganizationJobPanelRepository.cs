using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public interface IOrganizationJobPanelRepository
{
    Task<Result<OrganizationJobPage>> ListAsync(long organizationId, int ownerId, int page, int pageSize, CancellationToken token);
    Task<Result> CancelPdfAsync(long organizationId, int ownerId, Guid id, CancellationToken token);
}
