using System.Data;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class OrganizationRbacRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<OrganizationRbacRepository> logger) : IOrganizationRbacRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<Result<List<OrganizationPermissionDto>>> PermissionsAsync(long organizationId, int actorUserId, CancellationToken token) =>
        ReadAsync<List<OrganizationPermissionDto>>(organizationId, actorUserId, "permissions", token);

    public Task<Result<List<OrganizationRoleDto>>> RolesAsync(long organizationId, int actorUserId, CancellationToken token) =>
        ReadAsync<List<OrganizationRoleDto>>(organizationId, actorUserId, "roles", token);

    public Task<Result<List<OrganizationMemberDto>>> MembersAsync(long organizationId, int actorUserId, CancellationToken token) =>
        ReadAsync<List<OrganizationMemberDto>>(organizationId, actorUserId, "members", token);

    public Task<Result<OrganizationRoleRefDto>> SetRoleAsync(long organizationId, int actorUserId, long? roleId,
        string name, List<string?> permissionCodes, CancellationToken token) =>
        ExecuteAsync<OrganizationRoleRefDto>("dbo.sp_Organization_SetRole", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, RoleId = roleId, Name = name,
            PermissionCodes = JsonSerializer.Serialize(permissionCodes)
        }, token);

    public Task<Result<bool>> SetMemberAsync(long organizationId, int actorUserId, int targetUserId,
        bool isActive, List<string?> roleIds, CancellationToken token) =>
        ExecuteAsync<bool>("dbo.sp_Organization_SetMember", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, TargetUserId = targetUserId, IsActive = isActive,
            RoleIds = JsonSerializer.Serialize(roleIds)
        }, token);

    private Task<Result<T>> ReadAsync<T>(long organizationId, int actorUserId, string kind, CancellationToken token) =>
        ExecuteAsync<T>("dbo.sp_Organization_GetRbac", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, ReadKind = kind
        }, token);

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, CancellationToken cancellationToken)
    {
        var result = await Result.TryAsync(async token =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(token);
            var row = await connection.QuerySingleAsync<RbacRow>(new CommandDefinition(procedure, parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: token));
            if (row.Status != 0)
                return Result<T>.Failure(row.Status switch
                {
                    1 => OrganizationErrors.NotAvailable(),
                    2 => OrganizationErrors.Forbidden(),
                    3 => OrganizationErrors.RbacTargetNotFound(),
                    4 => OrganizationErrors.InvalidRbacRequest(),
                    5 => OrganizationErrors.LastAdministrator(),
                    6 => OrganizationErrors.RoleNameConflict(),
                    _ => throw new InvalidOperationException("Unknown organization RBAC status.")
                });

            var payload = JsonSerializer.Deserialize<T>(row.Payload ?? throw new InvalidOperationException("Missing RBAC response."), JsonOptions);
            return Result<T>.Success(payload ?? throw new InvalidOperationException("Null organization RBAC response."));
        }, ClassifyFailure, cancellationToken);

        return result.Match(value => value, error => Result<T>.Failure(error));
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "An organization RBAC database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record RbacRow(int Status, string? Payload);
}
