using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableDefinitionsQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableDefinitionsQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<GetDataTableDefinitionsQuery, List<DataTableDefinitionSummaryDto>>
{
    /// <inheritdoc />
    public async ValueTask<Result<List<DataTableDefinitionSummaryDto>, RequestError>> Handle(
        GetDataTableDefinitionsQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0)
                return Result<List<DataTableDefinitionSummaryDto>>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            var scopedResult = await scoped.DefinitionAsync(scope.OrganizationId,scope.ActorUserId,LabRequestGridPolicy.TableKey,cancellationToken);
            return scopedResult.Map(definition => new List<DataTableDefinitionSummaryDto> {new(definition.Definition.TableKey,definition.Definition.Title,definition.Definition.Description,definition.Definition.DefinitionVersion)}).ToRequestResult();
        }

        var result = await repository.GetDefinitionsAsync(cancellationToken);

        return result
            .Map(definitions => definitions.Where(definition => providerRegistry.IsRegistered(definition.TableKey)).ToList())
            .ToRequestResult();
    }
}

/// <summary>Handles <see cref="GetDataTableDefinitionQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableDefinitionQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<GetDataTableDefinitionQuery, DataTableDefinitionDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableDefinitionDto, RequestError>> Handle(
        GetDataTableDefinitionQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0)
                return Result<DataTableDefinitionDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            var scopedResult = await scoped.DefinitionAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,cancellationToken);
            return scopedResult.Map(definition=>definition.Definition).ToRequestResult();
        }

        var result = providerRegistry.IsRegistered(request.TableKey)
            ? await repository.GetDefinitionAsync(request.TableKey, cancellationToken)
            : Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound(request.TableKey));

        return result.ToRequestResult();
    }
}
