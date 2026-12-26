using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

public sealed record OrganizationPermissionDto(string Code);
public sealed record OrganizationRoleRefDto(string RoleId);
public sealed record OrganizationRoleDto(string RoleId, string Name, List<OrganizationPermissionDto> Permissions);
public sealed record OrganizationMemberDto(int UserId, bool IsActive, List<OrganizationRoleRefDto> Roles);

public sealed record SetOrganizationRoleRequest(string? Name, List<string?>? PermissionCodes);
public sealed record SetOrganizationMemberRequest(bool? IsActive, List<string?>? RoleIds);

public sealed record ListOrganizationPermissionsQuery(long OrganizationId) : IQuery<List<OrganizationPermissionDto>>;
public sealed record ListOrganizationRolesQuery(long OrganizationId) : IQuery<List<OrganizationRoleDto>>;
public sealed record ListOrganizationMembersQuery(long OrganizationId) : IQuery<List<OrganizationMemberDto>>;
public sealed record SetOrganizationRoleCommand(long OrganizationId, string? RoleId, SetOrganizationRoleRequest Request)
    : ICommand<OrganizationRoleRefDto>;
public sealed record SetOrganizationMemberCommand(long OrganizationId, int TargetUserId, SetOrganizationMemberRequest Request)
    : ICommand<bool>;
