using System.Data;
using System.Globalization;
using System.Text.Json;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Features;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestTransitionRepository(IDbConnectionFactory connectionFactory, IUnitOfWorkFactory unitOfWorkFactory,
    ILogger<LabRequestTransitionRepository> logger) : ILabRequestTransitionRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public async Task<Result<LabRequestTransitionSnapshot>> LoadAsync(int actorUserId, long organizationId, long requestId,
        string operation, CancellationToken token)
    {
        var result = await Result.TryAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            var row = await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition("dbo.sp_LabRequest_TransitionContext",
                new { ActorUserId = actorUserId, OrganizationId = organizationId, RequestId = requestId, Operation = operation },
                commandType: CommandType.StoredProcedure, cancellationToken: ct));
            if (row.Status != 0)
                return Result<LabRequestTransitionSnapshot>.Failure(MapStatus(row.Status));

            var snapshot = row.Payload is null ? null : JsonSerializer.Deserialize<LabRequestTransitionSnapshot>(row.Payload, JsonOptions);
            return snapshot is null || snapshot.OrganizationId != organizationId || snapshot.RequestId != requestId
                || snapshot.CreatedByUserId <= 0 || snapshot.SubmittedByUserId is <= 0
                || !LabRequestTransitionRules.IsState(snapshot.State) || !LabRequestRules.IsVersion(snapshot.Version)
                ? Result<LabRequestTransitionSnapshot>.Failure(InvalidResponse(row.Status))
                : Result<LabRequestTransitionSnapshot>.Success(snapshot);
        }, ClassifyFailure, token);
        return result.Match(value => value, Result<LabRequestTransitionSnapshot>.Failure);
    }

    public async Task<Result<LabRequestTransitionDto>> TransitionAsync(int actorUserId, long organizationId, long requestId,
        LabRequestTransitionPlan plan, string idempotencyKey, byte[] expectedVersion, CancellationToken token)
    {
        var result = await Result.TryAsync(async ct =>
        {
            await using var unit = unitOfWorkFactory.Create();
            await unit.BeginTransactionAsync(ct);
            var parameters = new DynamicParameters(new { ActorUserId = actorUserId, OrganizationId = organizationId,
                RequestId = requestId, Operation = plan.Operation, IdempotencyKey = idempotencyKey,
                ExpectedVersion = expectedVersion, CorrelationId = LabRequestCorrelation.Generate() });
            parameters.Add("EffectiveCorrelationId", dbType: DbType.AnsiString, direction: ParameterDirection.Output, size: 32);
            var row = await unit.Connection.QuerySingleAsync<SqlResponse>(new CommandDefinition("dbo.sp_LabRequest_Transition",
                parameters, transaction: unit.Transaction, commandType: CommandType.StoredProcedure, cancellationToken: ct));
            if (row.Status != 0)
            {
                await unit.RollbackAsync(ct);
                return Result<LabRequestTransitionDto>.Failure(MapStatus(row.Status));
            }

            var receipt = row.Payload is null ? null : JsonSerializer.Deserialize<LabRequestTransitionDto>(row.Payload, JsonOptions);
            if (receipt is null || receipt.OrganizationId != organizationId.ToString(CultureInfo.InvariantCulture)
                || receipt.RequestId != requestId.ToString(CultureInfo.InvariantCulture) || receipt.State != plan.TargetState
                || !LabRequestRules.IsVersion(receipt.Version))
            {
                await unit.RollbackAsync(ct);
                return Result<LabRequestTransitionDto>.Failure(InvalidResponse(row.Status));
            }
            await unit.CommitAsync(ct);
            LabRequestCorrelation.SetEffective(parameters.Get<string?>("EffectiveCorrelationId"));
            return Result<LabRequestTransitionDto>.Success(receipt);
        }, ClassifyFailure, token);
        return result.Match(value => value, Result<LabRequestTransitionDto>.Failure);
    }

    private Error MapStatus(int status) => status switch
    {
        1 => LabRequestErrors.OrganizationNotAvailable(),
        2 => LabRequestErrors.Forbidden(),
        3 => LabRequestErrors.NotFound(),
        4 => LabRequestErrors.Invalid(),
        5 => LabRequestErrors.SeparationRequired(),
        6 => LabRequestErrors.Conflict(),
        7 => LabRequestErrors.IdempotencyConflict(),
        _ => InvalidResponse(status)
    };

    private Error InvalidResponse(int status)
    {
        logger.LogError("An invalid laboratory transition database response was received (status {Status}).", status);
        return CommonErrors.DatabaseError();
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A laboratory transition database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record SqlResponse(int Status, string? Payload);
}
