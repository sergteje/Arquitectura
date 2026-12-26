using System.Data;
using System.Globalization;
using System.Text.Json;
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

public sealed class OrganizationSettingsRepository(IDbConnectionFactory connectionFactory,
    ILogger<OrganizationSettingsRepository> logger) : IOrganizationSettingsRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public Task<Result<OrganizationSettingsDto>> ReadAsync(long organizationId, int actor, long? branchId, CancellationToken token) =>
        ExecuteAsync(organizationId, branchId, new { OrganizationId = organizationId, ActorUserId = actor, BranchId = branchId }, token);

    public Task<Result<OrganizationSettingsDto>> WriteAsync(long organizationId, int actor, long? branchId, byte[] version,
        bool? importEnabled, int? defaultPageSize, CancellationToken token) =>
        ExecuteAsync(organizationId, branchId, new { OrganizationId = organizationId, ActorUserId = actor, BranchId = branchId,
            Write = true, ExpectedVersion = version, ImportEnabled = importEnabled, DefaultPageSize = defaultPageSize }, token);

    private async Task<Result<OrganizationSettingsDto>> ExecuteAsync(long org, long? branch, object parameters, CancellationToken token)
    {
        var result = await Result.TryAsync(async cancellationToken =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var row = await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition("dbo.sp_Organization_Settings", parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
            if (row.Status != 0)
                return Result<OrganizationSettingsDto>.Failure(row.Status switch
                {
                    1 => OrganizationErrors.NotAvailable(),
                    2 => OrganizationErrors.Forbidden(),
                    3 => OrganizationSettingsErrors.BranchUnavailable(),
                    4 => OrganizationSettingsErrors.Invalid(),
                    5 => OrganizationSettingsErrors.Conflict(),
                    _ => throw new InvalidOperationException("Unknown organization settings status.")
                });
            var value = JsonSerializer.Deserialize<OrganizationSettingsDto>(row.Payload ?? "", JsonOptions);
            if (value is null || value.BranchId != branch?.ToString(CultureInfo.InvariantCulture)
                || value.Version is not { Length: 16 } || !value.Version.All(Uri.IsHexDigit)
                || value.DefaultPageSize is < 10 or > 100 || value.EffectiveDefaultPageSize is < 10 or > 100
                || (value.ImportEnabled.HasValue && value.ImportEnabled != value.EffectiveImportEnabled)
                || (value.DefaultPageSize.HasValue && value.DefaultPageSize != value.EffectiveDefaultPageSize))
                throw new InvalidOperationException("Invalid organization settings response.");
            return Result<OrganizationSettingsDto>.Success(value);
        }, exception =>
        {
            logger.LogError(exception, "Organization settings operation failed for {OrganizationId}", org);
            return SqlErrorClassification.Classify(exception);
        }, token);
        return result.Bind(static value => value);
    }
    private sealed record SqlResponse(int Status, string? Payload);
}
