using BuildingBlocks.Infrastructure.Jobs;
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

/// <summary>Transition and receipt are committed by the application's one existing unit of work.
/// The procedure does not create, commit or roll back an independent transaction.</summary>
public sealed class LabRequestSubmissionRepository(IUnitOfWorkFactory unitOfWorkFactory,
    ILogger<LabRequestSubmissionRepository> logger) : ILabRequestSubmissionRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public async Task<Result<LabRequestSubmissionDto>> SubmitAsync(int actorUserId, long organizationId, long requestId,
        string idempotencyKey, byte[] expectedVersion, CancellationToken token)
    {
        return await Result.TryResultAsync(async cancellationToken =>
        {
            await using var unit = unitOfWorkFactory.Create();
            await unit.BeginTransactionAsync(cancellationToken);
            // Pass the exact transaction acquired by IUnitOfWork, never open a second connection.
            var parameters = new DynamicParameters(new { ActorUserId = actorUserId, OrganizationId = organizationId,
                RequestId = requestId, IdempotencyKey = idempotencyKey, ExpectedVersion = expectedVersion,
                CorrelationId = LabRequestCorrelation.Generate(), TraceParent = DurableJobTrace.CaptureServerTraceParent() });
            parameters.Add("EffectiveCorrelationId", dbType: DbType.AnsiString, direction: ParameterDirection.Output, size: 32);
            var response = await unit.Connection.QuerySingleAsync<SqlResponse>(new CommandDefinition(
                "dbo.sp_LabRequest_Submit", parameters,
                transaction: unit.Transaction, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
            if (response.Status != 0)
            {
                await unit.RollbackAsync(cancellationToken);
                return Result<LabRequestSubmissionDto>.Failure(response.Status switch
                {
                    1 => LabRequestErrors.OrganizationNotAvailable(),
                    2 => LabRequestErrors.Forbidden(),
                    3 => LabRequestErrors.NotFound(),
                    4 => LabRequestErrors.Invalid(),
                    6 => LabRequestErrors.Conflict(),
                    7 => LabRequestErrors.IdempotencyConflict(),
                    22 => LabRequestErrors.SeriesUnavailable(),
                    _ => InvalidResponse(response.Status)
                });
            }

            // Malformed infrastructure responses cannot commit a mutation.
            var value = response.Payload is null ? null : JsonSerializer.Deserialize<LabRequestSubmissionDto>(response.Payload, JsonOptions);
            if (value is null
                || value.OrganizationId != organizationId.ToString(CultureInfo.InvariantCulture)
                || value.RequestId != requestId.ToString(CultureInfo.InvariantCulture)
                || value.State != "submitted" || !LabRequestRules.IsVersion(value.Version)
                || !LabRequestRules.IsDocumentNumber(value.DocumentNumber))
            {
                await unit.RollbackAsync(cancellationToken);
                return Result<LabRequestSubmissionDto>.Failure(InvalidResponse(response.Status));
            }
            await unit.CommitAsync(cancellationToken);
            // A replay uses the original committed audit correlation. Legacy pre-audit receipts
            // may have none; do not attach a new candidate that never existed in SQL.
            LabRequestCorrelation.SetEffective(parameters.Get<string?>("EffectiveCorrelationId"));
            return Result<LabRequestSubmissionDto>.Success(value);
        }, ClassifyFailure, token);
    }

    private Error InvalidResponse(int status)
    {
        logger.LogError("An invalid submission database response was received (status {Status}).", status);
        return CommonErrors.DatabaseError();
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A laboratory request submission database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record SqlResponse(int Status, string? Payload);
}
