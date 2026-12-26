using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public interface IOrganizationSettingsRepository
{
    Task<Result<OrganizationSettingsDto>> ReadAsync(long organizationId, int actor, long? branchId, CancellationToken token);
    Task<Result<OrganizationSettingsDto>> WriteAsync(long organizationId, int actor, long? branchId, byte[] version,
        bool? importEnabled, int? defaultPageSize, CancellationToken token);
}
