using System.Data;
using System.Text.Json;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestRepository(IDbConnectionFactory connectionFactory, ILogger<LabRequestRepository> logger)
    : ILabRequestRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public Task<Result<LabRequestPage>> ListAsync(int actorUserId, long organizationId, int page, int pageSize, CancellationToken token) =>
        ExecuteAsync<LabRequestPage>("dbo.sp_LabRequest_Read", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = (long?)null, Page = page, PageSize = pageSize }, token);

    public Task<Result<LabRequestDto>> GetAsync(int actorUserId, long organizationId, long requestId, CancellationToken token) =>
        ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Read", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, Page = 1, PageSize = 1 }, token);

    public Task<Result<LabRequestDto>> SaveAsync(int actorUserId, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token) =>
        ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Save", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, ExpectedVersion = expectedVersion, body.Subject, body.Notes,
            LinesJson = JsonSerializer.Serialize(body.Lines, JsonOptions) }, token);

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, CancellationToken cancellationToken)
    {
        var result = await Result.TryAsync(async token =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(token);
            var row = await connection.QuerySingleAsync<SqlResponse>(new CommandDefinition(procedure, parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: token));
            if (row.Status != 0)
                return Result<T>.Failure(row.Status switch
                {
                    1 => LabRequestErrors.OrganizationNotAvailable(),
                    2 => LabRequestErrors.Forbidden(),
                    3 => LabRequestErrors.NotFound(),
                    4 => LabRequestErrors.Invalid(),
                    6 => LabRequestErrors.Conflict(),
                    _ => InvalidResponse(row.Status)
                });

            if (row.Payload is null)
                return Result<T>.Failure(InvalidResponse(row.Status));
            var value = JsonSerializer.Deserialize<T>(row.Payload, JsonOptions);
            return value is null ? Result<T>.Failure(InvalidResponse(row.Status)) : Result<T>.Success(value);
        }, ClassifyFailure, cancellationToken);

        return result.Match(value => value, error => Result<T>.Failure(error));
    }

    private Error InvalidResponse(int status)
    {
        logger.LogError("An invalid laboratory request database response was received (status {Status}).", status);
        return CommonErrors.DatabaseError();
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A laboratory request database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record SqlResponse(int Status, string? Payload);
}
