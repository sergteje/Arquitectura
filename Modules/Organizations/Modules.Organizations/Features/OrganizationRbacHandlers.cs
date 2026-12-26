using BuildingBlocks.Abstractions.Mediator;
using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class ListOrganizationPermissionsHandler(OrganizationRbac rbac)
    : IRequestHandler<ListOrganizationPermissionsQuery, List<OrganizationPermissionDto>>
{
    public async ValueTask<Result<List<OrganizationPermissionDto>, RequestError>> Handle(
        ListOrganizationPermissionsQuery request, CancellationToken cancellationToken) =>
        (await rbac.PermissionsAsync(request.OrganizationId, cancellationToken)).ToRequestResult();
}

public sealed class ListOrganizationRolesHandler(OrganizationRbac rbac)
    : IRequestHandler<ListOrganizationRolesQuery, List<OrganizationRoleDto>>
{
    public async ValueTask<Result<List<OrganizationRoleDto>, RequestError>> Handle(
        ListOrganizationRolesQuery request, CancellationToken cancellationToken) =>
        (await rbac.RolesAsync(request.OrganizationId, cancellationToken)).ToRequestResult();
}

public sealed class ListOrganizationMembersHandler(OrganizationRbac rbac)
    : IRequestHandler<ListOrganizationMembersQuery, List<OrganizationMemberDto>>
{
    public async ValueTask<Result<List<OrganizationMemberDto>, RequestError>> Handle(
        ListOrganizationMembersQuery request, CancellationToken cancellationToken) =>
        (await rbac.MembersAsync(request.OrganizationId, cancellationToken)).ToRequestResult();
}

public sealed class SetOrganizationRoleHandler(OrganizationRbac rbac)
    : IRequestHandler<SetOrganizationRoleCommand, OrganizationRoleRefDto>
{
    public async ValueTask<Result<OrganizationRoleRefDto, RequestError>> Handle(
        SetOrganizationRoleCommand request, CancellationToken cancellationToken) =>
        (await rbac.SetRoleAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class SetOrganizationMemberHandler(OrganizationRbac rbac)
    : IRequestHandler<SetOrganizationMemberCommand, bool>
{
    public async ValueTask<Result<bool, RequestError>> Handle(
        SetOrganizationMemberCommand request, CancellationToken cancellationToken) =>
        (await rbac.SetMemberAsync(request, cancellationToken)).ToRequestResult();
}
