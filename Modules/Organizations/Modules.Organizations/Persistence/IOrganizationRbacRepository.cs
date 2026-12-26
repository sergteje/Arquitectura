using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public interface IOrganizationRbacRepository
{
    Task<Result<List<OrganizationPermissionDto>>> PermissionsAsync(long organizationId, int actorUserId, CancellationToken token);
    Task<Result<List<OrganizationRoleDto>>> RolesAsync(long organizationId, int actorUserId, CancellationToken token);
    Task<Result<List<OrganizationMemberDto>>> MembersAsync(long organizationId, int actorUserId, CancellationToken token);
    Task<Result<OrganizationRoleRefDto>> SetRoleAsync(long organizationId, int actorUserId, long? roleId,
        string name, List<string?> permissionCodes, CancellationToken token);
    Task<Result<bool>> SetMemberAsync(long organizationId, int actorUserId, int targetUserId,
        bool isActive, List<string?> roleIds, CancellationToken token);
}
