using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableDefinitionsQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableDefinitionsQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableDefinitionsQuery, List<DataTableDefinitionSummaryDto>>
{
    /// <inheritdoc />
    public async ValueTask<Result<List<DataTableDefinitionSummaryDto>, RequestError>> Handle(
        GetDataTableDefinitionsQuery request,
        CancellationToken cancellationToken)
    {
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
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableDefinitionQuery, DataTableDefinitionDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableDefinitionDto, RequestError>> Handle(
        GetDataTableDefinitionQuery request,
        CancellationToken cancellationToken)
    {
        var result = providerRegistry.IsRegistered(request.TableKey)
            ? await repository.GetDefinitionAsync(request.TableKey, cancellationToken)
            : Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound(request.TableKey));

        return result.ToRequestResult();
    }
}
