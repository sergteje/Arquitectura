using BuildingBlocks.Infrastructure.Jobs;
using System.Data;
using System.Data.Common;
using System.Text.Json;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Scoped;
using Modules.DataTable.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Infrastructure.Persistence.Scoped;

public sealed class LabRequestGridRepository(IDbConnectionFactory connectionFactory,
    ILogger<LabRequestGridRepository> logger) : ILabRequestGridRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public Task<Result<LabRequestGridDefinition>> GetDefinitionAsync(long organizationId, int actorUserId,
        LabRequestGridAccessMask? required, CancellationToken token) =>
        ExecuteAsync(async (connection, ct) =>
        {
            using var multi = await connection.QueryMultipleAsync(Command("sp_LabRequestGrid_Definition",
                new { organizationId, actorUserId, RequiredAccessMask = (byte?)required }, ct));
            var outcome = await multi.ReadFirstAsync<DefinitionOutcome>();
            if (outcome.Status != 0) return Failure<LabRequestGridDefinition>(MapStatus(outcome.Status));
            var mask = (LabRequestGridAccessMask)outcome.AccessMask;
            if (!LabRequestGridPolicy.IsValid(mask) || (required is not null && required != mask))
                return Failure<LabRequestGridDefinition>(LabRequestGridErrors.InvalidProjection());
            var definition = await multi.ReadFirstAsync<dynamic>();
            var columns = new List<DataTableColumnDefinitionDto>();
            foreach (var column in await multi.ReadAsync<dynamic>())
            {
                var mapped = (DataTableColumnDefinitionDto)DataTableRepository.MapColumn(column);
                if (!LabRequestGridPolicy.IsColumnAllowed(mask, mapped.Key))
                    return Failure<LabRequestGridDefinition>(LabRequestGridErrors.InvalidProjection());
                columns.Add(mapped);
            }
            if ((string)definition.TableKey != LabRequestGridPolicy.TableKey || columns.Count == 0
                || columns.Select(column => column.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Count)
                return Failure<LabRequestGridDefinition>(LabRequestGridErrors.InvalidProjection());
            var dto = new DataTableDefinitionDto((string)definition.TableKey, (string)definition.Title,
                (string?)definition.Description, (int)definition.DefinitionVersion, (int)definition.DefaultPageSize,
                (int)definition.MaxPageSize, (string)definition.DefaultDensity,
                new DataTableCapabilitiesDto((bool)definition.AllowGlobalSearch, (bool)definition.AllowColumnReorder,
                    (bool)definition.AllowColumnResize, (bool)definition.AllowColumnVisibility, (bool)definition.AllowColumnPinning,
                    (bool)definition.AllowSelection, (bool)definition.AllowExport), columns);
            return Result<LabRequestGridDefinition>.Success(new(new(organizationId, actorUserId, mask), dto));
        }, token);

    public Task<Result<DataTablePreferencesResponseDto>> PreferencesAsync(LabRequestGridAccess access,
        GridPreferenceOperation operation, SaveDataTablePreferencesRequestDto? request, CancellationToken token) =>
        ExecuteAsync(async (connection, ct) =>
        {
            using var multi = await connection.QueryMultipleAsync(Command("sp_LabRequestGrid_Preferences", new
            {
                access.OrganizationId, access.ActorUserId, AccessMask = (byte)access.Required,
                Operation = operation.ToString().ToLowerInvariant(),
                PreferencesJson = request?.Preferences is null ? null : JsonSerializer.Serialize(request.Preferences, JsonOptions),
                SchemaVersion = request?.SchemaVersion ?? 1, ExpectedRevision = request?.ExpectedRevision,
            }, ct));
            var outcome = await multi.ReadFirstAsync<PreferenceOutcome>();
            if (outcome.Status != 0)
                return Failure<DataTablePreferencesResponseDto>(outcome.Status == 4
                    ? DataTableErrors.PreferencesConflict(outcome.Revision ?? 0)
                    : outcome.Status == 3 ? DataTableErrors.InvalidPreferences() : MapStatus(outcome.Status));
            if (operation == GridPreferenceOperation.Get)
            {
                var row = await multi.ReadFirstOrDefaultAsync<PreferenceRow>();
                if (row is null) return Result<DataTablePreferencesResponseDto>.Success(new());
                var preferences = JsonSerializer.Deserialize<DataTablePreferencesDto>(row.PreferencesJson, JsonOptions);
                if (preferences is null) return Failure<DataTablePreferencesResponseDto>(LabRequestGridErrors.InvalidProjection());
                return Result<DataTablePreferencesResponseDto>.Success(new()
                { SchemaVersion = row.SchemaVersion, Revision = row.Revision, UpdatedAt = row.UpdatedAt, Preferences = preferences });
            }
            return Result<DataTablePreferencesResponseDto>.Success(new()
            { SchemaVersion = request?.SchemaVersion ?? 1, Revision = outcome.Revision ?? 0, UpdatedAt = outcome.UpdatedAt, Preferences = request?.Preferences });
        }, token);

    public async Task<Result<List<DataTableViewDto>>> ViewsAsync(LabRequestGridAccess access, GridViewOperation operation,
        int? id, SaveDataTableViewRequestDto? request, CancellationToken token)
    {
        var result = await ExecuteAsync(async (connection, ct) =>
        {
            using var multi = await connection.QueryMultipleAsync(Command("sp_LabRequestGrid_Views", new
            {
                access.OrganizationId, access.ActorUserId, AccessMask = (byte)access.Required,
                Operation = operation.ToString().ToLowerInvariant(), Id = id, Name = request?.Name, Description = request?.Description,
                ConfigurationJson = request?.Configuration is null ? null : JsonSerializer.Serialize(request.Configuration, JsonOptions),
                IsShared = request?.IsShared ?? false,
            }, ct));
            var outcome = await multi.ReadFirstAsync<ViewOutcome>();
            if (outcome.Status != 0) return Failure<ViewResponse>(outcome.Status switch
            {
                3 => DataTableErrors.InvalidViewConfiguration(),
                5 => DataTableErrors.ViewNotFound(),
                6 => DataTableErrors.ViewNameConflict(),
                _ => MapStatus(outcome.Status),
            });
            var views = new List<DataTableViewDto>();
            if (operation is GridViewOperation.Get or GridViewOperation.List)
            {
                foreach (var row in await multi.ReadAsync<ViewRow>())
                {
                    var configuration = JsonSerializer.Deserialize<DataTableViewConfigurationDto>(row.ConfigurationJson, JsonOptions);
                    if (configuration is null || row.TableKey != LabRequestGridPolicy.TableKey
                        || (!row.IsOwner && !row.IsShared) || (row.IsShared && !access.CanReadAllRows))
                        return Failure<ViewResponse>(LabRequestGridErrors.InvalidProjection());
                    views.Add(new(row.Id,row.TableKey,row.Name,row.Description,configuration,row.IsDefault,
                        row.IsShared,row.IsOwner,row.CreatedAt,row.UpdatedAt));
                }
            }
            return Result<ViewResponse>.Success(new(outcome.Id, views));
        }, token);
        var readBack = operation is GridViewOperation.Create or GridViewOperation.Update or GridViewOperation.Default;
        return await result.Ensure(response => response is not null, () => LabRequestGridErrors.InvalidProjection())
            .Ensure(response => !readBack || response.Id is not null, () => LabRequestGridErrors.InvalidProjection())
            .Match(response => readBack ? ViewsAsync(access, GridViewOperation.Get, response.Id!.Value, null, token)
                : Task.FromResult(Result<List<DataTableViewDto>>.Success(response.Views)),
                error => Task.FromResult(Failure<List<DataTableViewDto>>(error)));
    }

    public Task<Result<DataTableExportResponseDto>> CreateExportAsync(LabRequestGridAccess access,ExportRequestPayload payload,CancellationToken token) =>
        ExecuteAsync(async (connection,ct) =>
        {
            var id=Guid.NewGuid();
            var outcome=await connection.QuerySingleAsync<string>(Command("sp_CreateExportRequest",new
            {
                RequestId=id,UserId=access.ActorUserId,TableKey=LabRequestGridPolicy.TableKey,access.OrganizationId,
                AccessMask=(byte)access.Required,payload.FiltersJson,payload.SortColumn,payload.SortDirection,
                payload.Search,payload.SortingJson,payload.Page,payload.PageSize,payload.AllFiltered,payload.Format,
                TraceParent=DurableJobTrace.CaptureServerTraceParent(),
            },ct));
            return outcome=="CREATED" ? Result<DataTableExportResponseDto>.Success(new(){RequestId=id,Message="Export started"})
                : Failure<DataTableExportResponseDto>(outcome switch
                {
                    "ORG_NOT_FOUND"=>LabRequestGridErrors.OrganizationNotAvailable(),
                    "FORBIDDEN"=>LabRequestGridErrors.Forbidden(),
                    "QUOTA"=>DataTableErrors.ExportQuotaExceeded(),
                    _=>DataTableErrors.ExportError(),
                });
        },token);

    public Task<Result<ExportRequestRecord>> GetExportAsync(long organizationId,int actorUserId,Guid requestId,CancellationToken token) =>
        ExecuteAsync(async (connection,ct) =>
        {
            using var multi=await connection.QueryMultipleAsync(Command("sp_GetScopedExportRequest",
                new{organizationId,UserId=actorUserId,requestId},ct));
            var status=await multi.ReadFirstAsync<int>();
            if(status!=0) return Failure<ExportRequestRecord>(status==3? DataTableErrors.ExportNotFound():MapStatus(status));
            var row=await multi.ReadFirstAsync<dynamic>();
            return ValidateRecord((ExportRequestRecord)DataTableRepository.MapExportRequest(row,true,includeTraceParent:false),organizationId,actorUserId,requestId);
        },token);

    public Task<Result<ExportRequestRecord>> ResolveWorkerExportAsync(int actorUserId,Guid requestId,CancellationToken token) =>
        ExecuteAsync(async (connection,ct) =>
        {
            var row=await connection.QueryFirstOrDefaultAsync(Command("sp_GetScopedExportWorkerRequest",new{UserId=actorUserId,requestId},ct));
            if(row is null) return Failure<ExportRequestRecord>(DataTableErrors.ExportNotFound());
            var record=(ExportRequestRecord)DataTableRepository.MapExportRequest(row,true);
            return ValidateRecord(record,record.OrganizationId,actorUserId,requestId);
        },token);

    private static Result<ExportRequestRecord> ValidateRecord(ExportRequestRecord record,long? organizationId,int actor,Guid requestId) =>
        record.OrganizationId is >0 && record.OrganizationId==organizationId && record.ActorUserId==actor && record.RequestId==requestId
            && record.TableKey==LabRequestGridPolicy.TableKey && LabRequestGridPolicy.IsValid((LabRequestGridAccessMask)record.AccessMask)
            ? Result<ExportRequestRecord>.Success(record)
            : Failure<ExportRequestRecord>(LabRequestGridErrors.InvalidProjection());

    private async Task<Result<T>> ExecuteAsync<T>(Func<DbConnection,CancellationToken,Task<Result<T>>> operation,CancellationToken token)
    {
        return await Result.TryResultAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            return await operation(connection,ct);
        }, exception =>
        {
            var error = SqlErrorClassification.Classify(exception, DataTableErrors.ConfigError);
            logger.LogError("Scoped grid storage operation failed: {Code}",error.Code);
            return error;
        },token);
    }

    private static CommandDefinition Command(string name,object args,CancellationToken token) =>
        new(name,args,commandType:CommandType.StoredProcedure,cancellationToken:token);
    private static Result<T> Failure<T>(Error error) => Result<T>.Failure(error);
    private static Error MapStatus(int status) => status switch
    {
        1 => LabRequestGridErrors.OrganizationNotAvailable(),
        2 => LabRequestGridErrors.Forbidden(),
        3 => DataTableErrors.TableNotFound(LabRequestGridPolicy.TableKey),
        _ => LabRequestGridErrors.InvalidProjection(),
    };
    private sealed record DefinitionOutcome(int Status,byte AccessMask);
    // Outcome shape varies according to expected SQL operation; parameterless DTOs allow missing columns.
    private sealed class PreferenceOutcome { public int Status { get; set; } public int? Revision { get; set; } public DateTime? UpdatedAt { get; set; } }
    private sealed record PreferenceRow(string PreferencesJson,int SchemaVersion,int Revision,DateTime? UpdatedAt);
    private sealed class ViewOutcome { public int Status { get; set; } public int? Id { get; set; } }
    private sealed record ViewRow(int Id,string TableKey,string Name,string? Description,string ConfigurationJson,
        bool IsDefault,bool IsShared,bool IsOwner,DateTime? CreatedAt,DateTime? UpdatedAt);
    private sealed record ViewResponse(int? Id,List<DataTableViewDto> Views);
}
