using System.Globalization;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class OrganizationRbac(ICurrentUser currentUser, IOrganizationRbacRepository repository)
    : IOrganizationPermissionAccess
{
    public async Task<Result<long>> RequireAsync(long? organizationId, string permissionCode, CancellationToken cancellationToken)
    {
        if (!OrganizationPermissionCodes.IsKnown(permissionCode))
            return Result<long>.Failure(OrganizationErrors.Forbidden());

        var scope = await WithActor(organizationId, (org, actor) => repository.PermissionsAsync(org, actor, cancellationToken));
        return scope.Match(
            codes => codes.Any(x => x.Code == permissionCode)
                ? Result<long>.Success(organizationId!.Value)
                : Result<long>.Failure(OrganizationErrors.Forbidden()),
            error => Result<long>.Failure(error));
    }

    public Task<Result<List<OrganizationPermissionDto>>> PermissionsAsync(long organizationId, CancellationToken token) =>
        WithActor(organizationId, (org, actor) => repository.PermissionsAsync(org, actor, token));

    public Task<Result<List<OrganizationRoleDto>>> RolesAsync(long organizationId, CancellationToken token) =>
        WithActor(organizationId, (org, actor) => repository.RolesAsync(org, actor, token));

    public Task<Result<List<OrganizationMemberDto>>> MembersAsync(long organizationId, CancellationToken token) =>
        WithActor(organizationId, (org, actor) => repository.MembersAsync(org, actor, token));

    public Task<Result<OrganizationRoleRefDto>> SetRoleAsync(SetOrganizationRoleCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
        {
            var request = command.Request;
            long? roleId = null;
            if (command.RoleId is { } rawId)
            {
                if (!TryParseRoleId(rawId, out var parsed))
                    return Invalid<OrganizationRoleRefDto>();
                roleId = parsed;
            }
            if (request.Name is not { Length: > 0 and <= 100 } name || string.IsNullOrWhiteSpace(name)
                || request.PermissionCodes is not { Count: <= 10 } codes
                || codes.Any(code => !OrganizationPermissionCodes.IsKnown(code))
                || codes.Distinct(StringComparer.Ordinal).Count() != codes.Count)
                return Invalid<OrganizationRoleRefDto>();

            return repository.SetRoleAsync(org, actor, roleId, name.Trim(), codes, token);
        });

    public Task<Result<bool>> SetMemberAsync(SetOrganizationMemberCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
        {
            var request = command.Request;
            if (command.TargetUserId <= 0 || request.IsActive is not { } active
                || request.RoleIds is not { Count: <= 32 } ids
                || ids.Any(id => !TryParseRoleId(id, out _))
                || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count
                || (!active && ids.Count != 0))
                return Invalid<bool>();

            return repository.SetMemberAsync(org, actor, command.TargetUserId, active, ids, token);
        });

    private Task<Result<T>> WithActor<T>(long? organizationId, Func<long, int, Task<Result<T>>> operation)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Task.FromResult(Result<T>.Failure(CommonErrors.AuthRequired()));
        if (organizationId is not > 0)
            return Task.FromResult(Result<T>.Failure(OrganizationErrors.ScopeRequired()));
        return operation(organizationId.Value, userId);
    }

    private static Task<Result<T>> Invalid<T>() => Task.FromResult(Result<T>.Failure(OrganizationErrors.InvalidRbacRequest()));

    private static bool TryParseRoleId(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);
}
