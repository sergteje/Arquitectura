using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableGridDataQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableGridDataQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<GetDataTableGridDataQuery, PaginatedResponse<Dictionary<string, object>>>
{
    /// <inheritdoc />
    public async ValueTask<Result<PaginatedResponse<Dictionary<string, object>>, RequestError>> Handle(
        GetDataTableGridDataQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0)
                return Result<PaginatedResponse<Dictionary<string, object>>>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.DataAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,request.Request,cancellationToken)).ToRequestResult();
        }

        var result = await DataTableGridQueryExecutor.ExecuteAsync(
            repository,
            providerRegistry,
            request.TableKey,
            request.Request,
            cancellationToken);

        return result.ToRequestResult();
    }
}

/// <summary>Shared execution path for grid data queries.</summary>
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

        return await repository.GetDefinitionAsync(tableKey, cancellationToken)
            .EnsureAsync(
                (definition, _) => ValueTask.FromResult(definition.Columns.Count > 0),
                DataTableErrors.TableNotFound(tableKey),
                cancellationToken)
            .BindAsync(
                (definition, _) => ValueTask.FromResult(
                    DataTableQueryRules.Validate(request, definition) is Error error
                        ? Result<DataTableDefinitionDto>.Failure(error)
                        : Result<DataTableDefinitionDto>.Success(definition)),
                cancellationToken)
            .BindAsync(
                async (definition, token) => await provider.ExecuteAsync(request, definition, token),
                cancellationToken);
    }
}
