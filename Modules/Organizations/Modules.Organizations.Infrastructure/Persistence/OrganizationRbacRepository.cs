using System.Data;
using System.Text.Json;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class OrganizationRbacRepository(
    IDbConnectionFactory connectionFactory,
    ILogger<OrganizationRbacRepository> logger) : IOrganizationRbacRepository, IOrganizationInvitationRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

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

    public Task<Result<List<OrganizationInvitationDto>>> ListInvitationsAsync(long organizationId, int actorUserId, CancellationToken token) =>
        ExecuteAsync<List<OrganizationInvitationDto>>("dbo.sp_Organization_ListInvitations", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId
        }, token, sensitive: true);

    public Task<Result<OrganizationInvitationReceiptDto>> IssueInvitationAsync(long organizationId, int actorUserId,
        int targetUserId, List<string?> roleIds, byte[] tokenHash, CancellationToken token) =>
        ExecuteAsync<OrganizationInvitationReceiptDto>("dbo.sp_Organization_IssueInvitation", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, TargetUserId = targetUserId,
            RoleIds = JsonSerializer.Serialize(roleIds), TokenHash = tokenHash
        }, token, sensitive: true);

    public Task<Result<OrganizationContextDto>> AcceptInvitationAsync(long organizationId, int actorUserId,
        byte[] tokenHash, CancellationToken token) =>
        ExecuteAsync<OrganizationContextDto>("dbo.sp_Organization_AcceptInvitation", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, TokenHash = tokenHash
        }, token, sensitive: true);

    public Task<Result<bool>> RevokeInvitationAsync(long organizationId, int actorUserId, long invitationId, CancellationToken token) =>
        ExecuteAsync<bool>("dbo.sp_Organization_RevokeInvitation", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, InvitationId = invitationId
        }, token, sensitive: true);

    private Task<Result<T>> ReadAsync<T>(long organizationId, int actorUserId, string kind, CancellationToken token) =>
        ExecuteAsync<T>("dbo.sp_Organization_GetRbac", new
        {
            OrganizationId = organizationId, ActorUserId = actorUserId, ReadKind = kind
        }, token);

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, CancellationToken cancellationToken,
        bool sensitive = false)
    {
        return await Result.TryResultAsync(async token =>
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
                    7 => OrganizationErrors.InvitationNotAvailable(),
                    8 => OrganizationErrors.MembershipAlreadyExists(),
                    _ => InvalidResponse("UnknownStatus", sensitive)
                });

            return Result<string?>.Success(row.Payload)
                .RequireValue(() => InvalidResponse("MissingPayload", sensitive))
                .Bind(json =>
                {
                    var payload = JsonSerializer.Deserialize<T>(json, JsonOptions);
                    return payload is not null
                        ? Result<T>.Success(payload).Ensure(value => !HasInvalidRows(value),
                            () => InvalidResponse("InvalidPayload", sensitive))
                        : Result<T>.Failure(InvalidResponse("InvalidPayload", sensitive));
                });
        }, sensitive ? ClassifySensitiveFailure : ClassifyFailure, cancellationToken);
    }

    // System.Text.Json checks required constructor members and nullable annotations above,
    // but generic collection element nullability is not enforced by the runtime serializer.
    // Malformed persistence payload is exceptional, never a successful list with phantom grants.
    private static bool HasInvalidRows<T>(T payload) => payload switch
    {
        List<OrganizationPermissionDto> rows => rows.Any(row => row is null),
        List<OrganizationRoleDto> rows => rows.Any(row => row?.Permissions is null || row.Permissions.Any(permission => permission is null)),
        List<OrganizationMemberDto> rows => rows.Any(row => row?.Roles is null || row.Roles.Any(role => role is null)),
        List<OrganizationInvitationDto> rows => rows.Any(row => row?.Roles is null || row.Roles.Any(role => role is null)),
        _ => false
    };

    private Error InvalidResponse(string reason, bool sensitive)
    {
        var error = CommonErrors.DatabaseError();
        // No parameters, invitation hashes or payload contents in contract diagnostics.
        logger.LogError("An organization {Operation} database response was invalid ({ErrorCode}, {Reason}).",
            sensitive ? "invitation" : "RBAC", error.Code, reason);
        return error;
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "An organization RBAC database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private Error ClassifySensitiveFailure(Exception exception)
    {
        var error = SqlErrorClassification.Classify(exception);
        // SQL errors may include parameter/constraint values. Never log invitation hashes or exception messages.
        logger.LogError("An organization invitation database operation failed ({ErrorCode}, {ExceptionType}).",
            error.Code, exception.GetType().Name);
        return error;
    }

    private sealed record RbacRow(int Status, string? Payload);
}
