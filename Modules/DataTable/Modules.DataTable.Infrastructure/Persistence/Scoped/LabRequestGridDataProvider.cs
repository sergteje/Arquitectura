using System.Data;
using System.Globalization;
using System.Text.Json;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Infrastructure.Persistence.Scoped;

/// <summary>Explicit scoped SQL grid. SQL authorizes the required row/column mask for every page.</summary>
public sealed class LabRequestGridDataProvider(IDbConnectionFactory connectionFactory,
    ILogger<LabRequestGridDataProvider> logger) : ILabRequestGridProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        LabRequestGridAccess access, DataTableQueryRequestDto request, DataTableDefinitionDto definition, CancellationToken token)
    {
        if (LabRequestGridQueryRules.Validate(request, definition, access) is Error validation)
            return Failed(validation);

        var result = await Result.TryAsync(async cancellationToken =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            var parameters = new
            {
                access.OrganizationId, access.ActorUserId, RequiredAccessMask = (byte)access.Required,
                Search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search,
                SortingJson = JsonSerializer.Serialize(request.Sorting, JsonOptions),
                FiltersJson = GridQueryPayload.SerializeFilters(request),
                GroupByJson = request.GroupBy is { Count: > 0 } groups
                    ? JsonSerializer.Serialize(groups.Select(column => column.Trim()), JsonOptions) : null,
                AggregatesJson = GridAggregatePlan.Build(definition),
                GroupPathJson = request.GroupPath is null ? null : JsonSerializer.Serialize(request.GroupPath, JsonOptions),
                request.Page, request.PageSize,
            };
            using var multi = await connection.QueryMultipleAsync(new CommandDefinition("dbo.sp_LabRequest_GridData", parameters,
                commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
            var status = await multi.ReadFirstAsync<int>();
            if (status != 0)
                return Failed(status switch
                {
                    1 => LabRequestGridErrors.OrganizationNotAvailable(),
                    2 => LabRequestGridErrors.Forbidden(),
                    3 => DataTableErrors.InvalidTableRequest(),
                    4 => DataTableErrors.GroupLimitExceeded(),
                    _ => LabRequestGridErrors.InvalidProjection(),
                });

            var rawRows = await multi.ReadAsync();
            var total = await multi.ReadFirstAsync<long>();
            if (total is < 0 or > int.MaxValue) return Failed(DataTableErrors.GroupLimitExceeded());

            var rows = new List<Dictionary<string, object>>();
            foreach (var raw in rawRows)
            {
                var mapped = NormalizeRow((IDictionary<string, object>)raw, definition, access.Required);
                if (!mapped.TryGetValue(out var row, out var error)) return Failed(error);
                if (row is null || (request.GroupBy is not { Count: > 0 }
                    && (!row.TryGetValue("Id", out var identity) || identity is not string)))
                    return Failed(LabRequestGridErrors.InvalidProjection());
                rows.Add(row);
            }
            return Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create(rows, request.Page, request.PageSize, (int)total));
        }, Classify, token);
        return result.Bind(static value => value);
    }

    // Defensive projection: unexpected data is a server fault, not quietly leaked or dropped.
    // Request ids cross the JSON boundary as exact canonical decimal strings, including >2^53.
    public static Result<Dictionary<string, object>> NormalizeRow(IDictionary<string, object> raw,
        DataTableDefinitionDto definition, LabRequestGridAccessMask mask)
    {
        if (!LabRequestGridPolicy.IsValid(mask) || !string.Equals(definition.TableKey, LabRequestGridPolicy.TableKey, StringComparison.OrdinalIgnoreCase))
            return Result<Dictionary<string, object>>.Failure(LabRequestGridErrors.Forbidden());
        var row = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in raw)
        {
            var key = pair.Key;
            if (!GridAccessPolicy.IsGroupMetadata(key)
                && (!LabRequestGridPolicy.IsColumnAllowed(mask, key) ||
                    !definition.Columns.Any(column => string.Equals(column.Key, key, StringComparison.OrdinalIgnoreCase))))
                return Result<Dictionary<string, object>>.Failure(LabRequestGridErrors.InvalidProjection());

            object? value = pair.Value is DBNull ? null : pair.Value;
            if (string.Equals(key, "Id", StringComparison.OrdinalIgnoreCase) && value is not null)
            {
                if (value is long number) value = number.ToString(CultureInfo.InvariantCulture);
                else if (value is int small) value = small.ToString(CultureInfo.InvariantCulture);
                if (value is not string identity || !LabRequestGridQueryRules.IsCanonicalIdentity(identity))
                    return Result<Dictionary<string, object>>.Failure(LabRequestGridErrors.InvalidProjection());
            }
            if (key == "__count" && value is long count && count > int.MaxValue)
                return Result<Dictionary<string, object>>.Failure(DataTableErrors.GroupLimitExceeded());
            if ((key is "CreatedAt" or "UpdatedAt") && value is DateTime date)
                value = DateTime.SpecifyKind(date, DateTimeKind.Utc);
            if (!row.TryAdd(key, value!))
                return Result<Dictionary<string, object>>.Failure(LabRequestGridErrors.InvalidProjection());
        }
        return Result<Dictionary<string, object>>.Success(row);
    }

    private Error Classify(Exception exception)
    {
        var error = SqlErrorClassification.Classify(exception, DataTableErrors.DataError);
        logger.LogError("A scoped laboratory grid query failed: {ErrorCode}", error.Code);
        return error;
    }

    private static Result<PaginatedResponse<Dictionary<string, object>>> Failed(Error error) =>
        Result<PaginatedResponse<Dictionary<string, object>>>.Failure(error);
}
