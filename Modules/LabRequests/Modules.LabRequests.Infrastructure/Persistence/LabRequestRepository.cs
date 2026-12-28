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
using ResulTus.Extensions;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestRepository(IDbConnectionFactory connectionFactory, ILogger<LabRequestRepository> logger)
    : ILabRequestRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public Task<Result<LabRequestAuditPage>> ListAuditAsync(int actorUserId, ListLabRequestAuditQuery query, CancellationToken token) =>
        ExecuteAsync<LabRequestAuditPage>("dbo.sp_LabRequest_ListAudit", new { ActorUserId = actorUserId, query.OrganizationId,
            FilterActorUserId = query.ActorUserId, query.RequestId, query.Action, query.Page, query.PageSize },
            value => value.Items is not null && value.Page == query.Page && value.PageSize == query.PageSize
                && value.TotalCount >= value.Items.Count && value.Items.Count <= query.PageSize && value.Items.All(item =>
                    item is not null && ValidId(item.AuditId) && ValidId(item.RequestId, query.RequestId)
                    && item.ActorUserId > 0 && (query.ActorUserId is null || item.ActorUserId == query.ActorUserId)
                    && LabRequestTransitionRules.IsHistoryAction(item.Action) && (query.Action is null || item.Action == query.Action)
                    && LabRequestTransitionRules.IsState(item.State) && (item.PreviousState is null || LabRequestTransitionRules.IsState(item.PreviousState))
                    && item.LineCount is >= 1 and <= LabRequestRules.MaximumLines
                    && item.PreviousLineCount is not (< 0 or > LabRequestRules.MaximumLines)), token);

    public Task<Result<LabRequestPage>> ListAsync(int actorUserId, long organizationId, int page, int pageSize, CancellationToken token) =>
        ExecuteAsync<LabRequestPage>("dbo.sp_LabRequest_Read", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = (long?)null, Page = page, PageSize = pageSize },
            value => value.Items is not null && value.Page == page && value.PageSize == pageSize && value.TotalCount >= value.Items.Count
                && value.Items.Count <= pageSize && value.Items.All(item => item is not null
                    && ValidId(item.OrganizationId, organizationId) && ValidId(item.RequestId) && LabRequestRules.IsVersion(item.Version)), token);

    public Task<Result<LabRequestDto>> GetAsync(int actorUserId, long organizationId, long requestId, CancellationToken token) =>
        ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Read", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, Page = 1, PageSize = 1 }, value => ValidDetail(value, organizationId, requestId), token);

    public Task<Result<LabRequestHistoryPage>> GetHistoryAsync(int actorUserId, long organizationId, long requestId,
        int page, int pageSize, CancellationToken token) =>
        ExecuteAsync<LabRequestHistoryPage>("dbo.sp_LabRequest_History", new { ActorUserId = actorUserId,
            OrganizationId = organizationId, RequestId = requestId, Page = page, PageSize = pageSize },
            value => value.Items is not null && value.Page == page && value.PageSize == pageSize && value.TotalCount >= value.Items.Count
                && value.Items.Count <= pageSize && value.Items.All(item => item is not null
                    && LabRequestTransitionRules.IsHistoryAction(item.Action) && LabRequestTransitionRules.IsState(item.State)
                    && (item.PreviousState is null || LabRequestTransitionRules.IsState(item.PreviousState))), token);

    public async Task<Result<LabRequestDto>> SaveAsync(int actorUserId, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token)
    {
        if (!LabCustomFieldRules.IsValuesBody(body.CustomFields))
            return Result<LabRequestDto>.Failure(LabCustomFieldErrors.Invalid());
        var pricing = LabRequestPricingRules.Calculate(body.Pricing, body.Lines?.Count ?? 0);
        if (!pricing.TryGetValue(out var calculated, out var pricingError))
            return Result<LabRequestDto>.Failure(pricingError);
        var correlation = LabRequestCorrelation.Generate();
        var result = await ExecuteAsync<LabRequestDto>("dbo.sp_LabRequest_Save", new { ActorUserId = actorUserId, OrganizationId = organizationId,
            RequestId = requestId, ExpectedVersion = expectedVersion, body.Subject, body.Notes,
            LinesJson = JsonSerializer.Serialize(body.Lines, JsonOptions), CorrelationId = correlation,
            TraceParent = DurableJobTrace.CaptureServerTraceParent(),
            PricingJson = calculated is null ? null : JsonSerializer.Serialize(calculated, JsonOptions),
            ExpectedCustomSchemaVersion = body.CustomFields is { } custom ? Convert.FromHexString(custom.SchemaVersion!) : null,
            CustomValuesJson = body.CustomFields is { } values ? JsonSerializer.Serialize(values.Values, JsonOptions) : null }, value => ValidDetail(value, organizationId, requestId)
                && (calculated is null ? value.Pricing is null : value.Pricing is { } pricingDto
                    && calculated.Currency == pricingDto.Currency && calculated.TotalMinor == pricingDto.TotalMinor
                    && calculated.Lines.SequenceEqual(pricingDto.Lines)), token);
        return result.Tap(_ => LabRequestCorrelation.SetEffective(correlation));
    }

    public Task<Result<LabCustomFieldSchemaDto>> GetCustomFieldsAsync(int actorUserId, long organizationId, bool includeInactive,
        CancellationToken token) => ExecuteAsync<LabCustomFieldSchemaDto>("dbo.sp_LabRequest_CustomFields_Read",
        new { ActorUserId = actorUserId, OrganizationId = organizationId, IncludeInactive = includeInactive },
        value => LabCustomFieldRules.IsSchemaProjection(value, includeInactive), token);

    public Task<Result<MutationLabCustomFieldDto>> SaveCustomFieldAsync(int actorUserId, long organizationId, long? fieldId,
        byte[] expectedSchemaVersion, SaveLabCustomFieldBody body, CancellationToken token) =>
        ExecuteAsync<MutationLabCustomFieldDto>("dbo.sp_LabRequest_CustomFields_Save",
            new { ActorUserId = actorUserId, OrganizationId = organizationId, FieldId = fieldId, ExpectedSchemaVersion = expectedSchemaVersion,
                body.Label, FieldType = body.Type, IsRequired = body.Required, body.IsActive, OptionsJson = JsonSerializer.Serialize(body.Options, JsonOptions) },
            value => ValidId(value.FieldId, fieldId) && LabRequestRules.IsVersion(value.SchemaVersion)
                && value.SchemaVersion != LabCustomFieldRules.EmptySchemaVersion, token);

    private static bool ValidId(string? value, long? expected = null) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
        && (expected is null || parsed == expected) && value == parsed.ToString(CultureInfo.InvariantCulture);

    private static bool ValidDetail(LabRequestDto value, long organizationId, long? requestId) =>
        ValidId(value.OrganizationId, organizationId) && ValidId(value.RequestId, requestId)
        && LabRequestRules.IsVersion(value.Version) && LabRequestRules.IsDocumentNumber(value.DocumentNumber) && value.Lines is { Count: >= 1 and <= LabRequestRules.MaximumLines }
        && LabCustomFieldRules.IsValuesProjection(value.CustomFields)
        && LabRequestPricingRules.IsProjection(value.Pricing, value.Lines.Count);

    private async Task<Result<T>> ExecuteAsync<T>(string procedure, object parameters, Func<T, bool> validateResponse, CancellationToken cancellationToken)
    {
        return await Result.TryResultAsync(async token =>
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
                    20 => LabCustomFieldErrors.SchemaConflict(),
                    21 => LabCustomFieldErrors.Invalid(),
                    22 => LabCustomFieldErrors.NotFound(),
                    23 => LabCustomFieldErrors.SchemaLimit(),
                    _ => InvalidResponse(row.Status)
                });

            if (row.Payload is null)
                return Result<T>.Failure(InvalidResponse(row.Status));
            var value = JsonSerializer.Deserialize<T>(row.Payload, JsonOptions);
            return value is null || !validateResponse(value)
                ? Result<T>.Failure(InvalidResponse(row.Status))
                : Result<T>.Success(value);
        }, ClassifyFailure, cancellationToken);
    }

    private Error InvalidResponse(int status)
    {
        logger.LogError("An invalid laboratory request database response was received (status {Status}).", status);
        return CommonErrors.DatabaseError();
    }

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError("A laboratory request database operation failed ({ExceptionType}). {StackTrace}",
            exception.GetType().Name, exception.StackTrace);
        return SqlErrorClassification.Classify(exception);
    }

    private sealed record SqlResponse(int Status, string? Payload);
}
