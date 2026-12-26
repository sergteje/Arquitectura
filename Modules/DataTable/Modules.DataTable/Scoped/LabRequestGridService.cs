using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Scoped;

/// <summary>Single neutral organization-scoped dataset, using Result composition for expected errors.</summary>
public sealed class LabRequestGridService(ILabRequestGridRepository repository, ILabRequestGridProvider provider)
{
    public Task<Result<LabRequestGridDefinition>> DefinitionAsync(long organizationId, int actorUserId, string tableKey,
        CancellationToken token) =>
        organizationId<=0 || actorUserId<=0 || !string.Equals(tableKey,LabRequestGridPolicy.TableKey,StringComparison.OrdinalIgnoreCase)
            ? Task.FromResult(Result<LabRequestGridDefinition>.Failure(DataTableErrors.TableNotFound(tableKey)))
            : repository.GetDefinitionAsync(organizationId,actorUserId,null,token);

    public async Task<Result<PaginatedResponse<Dictionary<string,object>>>> DataAsync(long org,int actor,string table,
        DataTableQueryRequestDto request,CancellationToken token) =>
        await DefinitionAsync(org,actor,table,token).BindAsync(async (scope,ct) =>
            await provider.ExecuteAsync(scope.Access,request,scope.Definition,ct),token);

    public async Task<Result<DataTablePreferencesResponseDto>> PreferencesAsync(long org,int actor,string table,
        GridPreferenceOperation operation,SaveDataTablePreferencesRequestDto? request,CancellationToken token) =>
        await DefinitionAsync(org,actor,table,token).BindAsync(async (scope,ct) =>
        {
            if (operation==GridPreferenceOperation.Save &&
                (request is null || request.SchemaVersion!=1 || request.ExpectedRevision<0 ||
                 DataTablePreferencesRules.Validate(request.Preferences,scope.Definition) is not null))
                return Result<DataTablePreferencesResponseDto>.Failure(DataTableErrors.InvalidPreferences());
            var result=await repository.PreferencesAsync(scope.Access,operation,request,ct);
            return result.Ensure(response => response.SchemaVersion==1 && response.Revision>=0
                && (response.Preferences is null ? response.Revision==0 :
                    DataTablePreferencesRules.Validate(response.Preferences,scope.Definition) is null),
                LabRequestGridErrors.InvalidProjection());
        },token);

    public async Task<Result<List<DataTableViewDto>>> ViewsAsync(long org,int actor,string table,GridViewOperation operation,
        int? id,SaveDataTableViewRequestDto? request,CancellationToken token) =>
        await DefinitionAsync(org,actor,table,token).BindAsync(async (scope,ct) =>
        {
            if (operation is GridViewOperation.Create or GridViewOperation.Update)
            {
                if (request?.Configuration is null || string.IsNullOrWhiteSpace(request.Name) || request.Name.Length>100
                    || request.Description?.Length>500 || ValidateView(request.Configuration,scope) is not null)
                    return Result<List<DataTableViewDto>>.Failure(DataTableErrors.InvalidViewConfiguration());
                if (request.IsShared && !scope.Access.CanReadAllRows)
                    return Result<List<DataTableViewDto>>.Failure(LabRequestGridErrors.Forbidden());
            }
            var result=await repository.ViewsAsync(scope.Access,operation,id,request,ct);
            return result.Ensure(views => views.All(view => ValidateView(view.Configuration,scope) is null),
                LabRequestGridErrors.InvalidProjection());
        },token);

    private static Error? ValidateView(DataTableViewConfigurationDto configuration,LabRequestGridDefinition scope) =>
        DataTableViewRules.Validate(configuration,scope.Definition)
        ?? LabRequestGridQueryRules.ValidateIdentity(new()
        {
            Filters=configuration.Filters??[],FilterGroup=configuration.FilterGroup,
        });
}
