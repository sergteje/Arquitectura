using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using ResulTus;

namespace Modules.DataTable.Providers;

/// <summary>Executes validated grid data queries for one table.</summary>
public interface IGridDataProvider
{
    /// <summary>Gets the table key this provider serves.</summary>
    string TableKey { get; }

    /// <summary>Executes one validated page request.</summary>
    /// <param name="request">The validated grid request.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>One page of rows keyed by column name, or a failure.</returns>
    Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        DataTableQueryRequestDto request,
        DataTableDefinitionDto definition,
        CancellationToken cancellationToken);
}
