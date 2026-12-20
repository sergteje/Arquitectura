using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;

namespace Modules.DataTable.Contracts;

/// <summary>Reads one page of grid data through the resolved provider.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="Request">The validated grid request.</param>
public record GetDataTableGridDataQuery(string TableKey, DataTableQueryRequestDto Request)
    : IQuery<PaginatedResponse<Dictionary<string, object>>>;

/// <summary>Lists the active table definitions exposed to the caller.</summary>
public record GetDataTableDefinitionsQuery : IQuery<List<DataTableDefinitionSummaryDto>>;

/// <summary>Reads one active table definition.</summary>
/// <param name="TableKey">The table identifier.</param>
public record GetDataTableDefinitionQuery(string TableKey) : IQuery<DataTableDefinitionDto>;

/// <summary>Reads the table configuration for a user.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTableConfigQuery(string TableKey, int UserId)
    : IQuery<DataTableConfigResponseDto>;

/// <summary>Reads one user's stored preferences for a table.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTablePreferencesQuery(string TableKey, int UserId)
    : IQuery<DataTablePreferencesResponseDto>;

/// <summary>Saves one user's preferences with optimistic concurrency.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Request">The save request.</param>
public record SaveDataTablePreferencesCommand(string TableKey, int UserId, SaveDataTablePreferencesRequestDto Request)
    : ICommand<DataTablePreferencesResponseDto>;

/// <summary>Deletes one user's stored preferences.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record DeleteDataTablePreferencesCommand(string TableKey, int UserId)
    : ICommand<Unit>;

/// <summary>Persists the user's table preferences.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Config">The preferences to persist.</param>
public record SaveDataTableConfigCommand(string TableKey, int UserId, SaveDataTableConfigRequestDto Config)
    : ICommand<Unit>;

/// <summary>Deletes the user's table preferences.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record ResetDataTableConfigCommand(string TableKey, int UserId)
    : ICommand<Unit>;

/// <summary>Reads one page of table data.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="Request">The paging, sort and filter request.</param>
public record GetDataTableDataQuery(string TableKey, DataTableRequestDto Request)
    : IQuery<DataResponseDto<Dictionary<string, object>>>;

/// <summary>Creates an export request.</summary>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Request">The export request.</param>
public record CreateDataTableExportCommand(int UserId, DataTableExportRequestDto Request)
    : ICommand<DataTableExportResponseDto>;
