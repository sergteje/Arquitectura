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
using ResulTus.Extensions;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class WorkContextRepository(IDbConnectionFactory connectionFactory, ILogger<WorkContextRepository> logger) : IWorkContextRepository
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public async Task<Result<WorkContextDto>> ExecuteAsync(long organizationId, int actorUserId, WorkContextOperation operation, CancellationToken token)
    {
        var result = await Result.TryAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            var row = await connection.QuerySingleAsync<Row>(new CommandDefinition("dbo.sp_Organization_WorkContext", new
            {
                OrganizationId = organizationId, ActorUserId = actorUserId, operation.Action, operation.Name, operation.BranchId,
                operation.WorkCenterId, operation.FiscalYearId, operation.PeriodId,
                StartsOn = operation.StartsOn?.ToDateTime(TimeOnly.MinValue), EndsOn = operation.EndsOn?.ToDateTime(TimeOnly.MinValue),
                operation.TargetUserId, operation.RequestId, DocumentDate = operation.DocumentDate?.ToDateTime(TimeOnly.MinValue),
                operation.ExpectedVersion
            }, commandType: CommandType.StoredProcedure, cancellationToken: ct));
            return row.Status == 0
                ? Result<WorkContextDto>.Success(JsonSerializer.Deserialize<WorkContextDto>(row.Payload!, Options)
                    ?? throw new InvalidOperationException("Missing work context payload."))
                : Result<WorkContextDto>.Failure(row.Status switch
                {
                    1 => OrganizationErrors.NotAvailable(), 2 => OrganizationErrors.Forbidden(),
                    3 => OrganizationErrors.WorkContextNotFound(), 4 => OrganizationErrors.InvalidWorkContext(),
                    6 => OrganizationErrors.WorkContextConflict(),
                    _ => throw new InvalidOperationException("Unexpected work context status.")
                });
        }, error =>
        {
            logger.LogError(error, "Work context persistence failed.");
            return SqlErrorClassification.Classify(error);
        }, token);
        return result.Bind(static value => value);
    }
    private sealed record Row(int Status, string? Payload);
}
