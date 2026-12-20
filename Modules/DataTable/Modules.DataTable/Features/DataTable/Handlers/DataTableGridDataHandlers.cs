using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableGridDataQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableGridDataQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableGridDataQuery, PaginatedResponse<Dictionary<string, object>>>
{
    /// <inheritdoc />
    public async Task<Result<PaginatedResponse<Dictionary<string, object>>, RequestError>> Handle(
        GetDataTableGridDataQuery request,
        CancellationToken cancellationToken)
    {
        var result = await DataTableGridQueryExecutor.ExecuteAsync(
            repository,
            providerRegistry,
            request.TableKey,
            request.Request,
            cancellationToken);

        return result.ToRequestResult();
    }
}

/// <summary>Shared execution path for grid data queries and the legacy data projection.</summary>
internal static class DataTableGridQueryExecutor
{
    /// <summary>Resolves the provider and definition, validates the request and executes the provider.</summary>
    /// <param name="repository">The data-table repository.</param>
    /// <param name="providerRegistry">The registered grid data providers.</param>
    /// <param name="tableKey">The table identifier.</param>
    /// <param name="request">The grid request.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The provider result or a not-found/validation failure.</returns>
    public static async Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        IDataTableRepository repository,
        IGridDataProviderRegistry providerRegistry,
        string tableKey,
        DataTableQueryRequestDto request,
        CancellationToken cancellationToken)
    {
        var provider = providerRegistry.Resolve(tableKey);
        if (provider is null)
        {
            return Result<PaginatedResponse<Dictionary<string, object>>>.Failure(
                DataTableErrors.TableNotFound(tableKey));
        }

        var definitionResult = await repository.GetDefinitionAsync(tableKey, cancellationToken);

        return await definitionResult.Match(
            async definition =>
            {
                if (definition.Columns.Count == 0)
                {
                    return Result<PaginatedResponse<Dictionary<string, object>>>.Failure(
                        DataTableErrors.TableNotFound(tableKey));
                }

                var validationError = DataTableQueryRules.Validate(request, definition);
                if (validationError is Error error)
                {
                    return Result<PaginatedResponse<Dictionary<string, object>>>.Failure(error);
                }

                return await provider.ExecuteAsync(request, cancellationToken);
            },
            error => Task.FromResult(Result<PaginatedResponse<Dictionary<string, object>>>.Failure(error)));
    }
}
