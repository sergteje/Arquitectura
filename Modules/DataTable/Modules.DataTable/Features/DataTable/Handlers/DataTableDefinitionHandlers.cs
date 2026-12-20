using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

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
    public async Task<Result<List<DataTableDefinitionSummaryDto>, RequestError>> Handle(
        GetDataTableDefinitionsQuery request,
        CancellationToken cancellationToken)
    {
        var result = await repository.GetDefinitionsAsync(cancellationToken);

        return result.Match(
            definitions => Result<List<DataTableDefinitionSummaryDto>>
                .Success(definitions.Where(definition => providerRegistry.IsRegistered(definition.TableKey)).ToList())
                .ToRequestResult(),
            error => Result<List<DataTableDefinitionSummaryDto>>.Failure(error).ToRequestResult());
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
    public async Task<Result<DataTableDefinitionDto, RequestError>> Handle(
        GetDataTableDefinitionQuery request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableDefinitionDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.GetDefinitionAsync(request.TableKey, cancellationToken);

        return result.ToRequestResult();
    }
}
