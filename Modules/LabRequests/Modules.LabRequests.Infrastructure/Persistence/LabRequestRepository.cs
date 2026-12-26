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
            RequestId = (long?)null, Page = page, PageSize = pageSize },
            value => value.Items is not null && value.Page == page && value.PageSize == pageSize && value.TotalCount >= value.Items.Count
                && value.Items.Count <= pageSize && value.Items.All(item => item is not null
                    && ValidId(item.OrganizationId, organizationId) && ValidId(item.RequestId) && LabRequestRules.IsVersion(item.Version)), token);

    public Task<Result<LabRequestDto>> GetAsync(int actorUserId, long organizationId, long requestId, CancellationToken token) =>
        ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Read", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, Page = 1, PageSize = 1 }, value => ValidDetail(value, organizationId, requestId), token);

    public async Task<Result<LabRequestDto>> SaveAsync(int actorUserId, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token)
    {
        var correlation = LabRequestCorrelation.Generate();
        var result = await ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Save", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, ExpectedVersion = expectedVersion, body.Subject, body.Notes,
            LinesJson = JsonSerializer.Serialize(body.Lines, JsonOptions), CorrelationId = correlation }, value => ValidDetail(value, organizationId, requestId), token);
        if (result.IsSuccess)
            LabRequestCorrelation.SetEffective(correlation);
        return result;
    }

    private static bool ValidId(string? value, long? expected = null) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
        && (expected is null || parsed == expected) && value == parsed.ToString(CultureInfo.InvariantCulture);

    private static bool ValidDetail(LabRequestDto value, long organizationId, long? requestId) =>
        ValidId(value.OrganizationId, organizationId) && ValidId(value.RequestId, requestId)
        && LabRequestRules.IsVersion(value.Version) && value.Lines is { Count: >= 1 and <= LabRequestRules.MaximumLines };

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, Func<T, bool> validateResponse, CancellationToken cancellationToken)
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
                    9 => CommonErrors.DatabaseError(),
                    _ => InvalidResponse(row.Status)
                });

            if (row.Payload is null)
                return Result<T>.Failure(InvalidResponse(row.Status));
            var value = JsonSerializer.Deserialize<T>(row.Payload, JsonOptions);
            return value is null || !validateResponse(value)
                ? Result<T>.Failure(InvalidResponse(row.Status))
                : Result<T>.Success(value);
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
