using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;

namespace Modules.DataTable.Contracts;

public sealed record OrganizationGridDemand(long OrganizationId,int ActorUserId);

/// <summary>Reads one page of grid data through the resolved provider.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="Request">The validated grid request.</param>
public record GetDataTableGridDataQuery(string TableKey, DataTableQueryRequestDto Request)
    : IQuery<PaginatedResponse<Dictionary<string, object>>>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Lists the active table definitions exposed to the caller.</summary>
public record GetDataTableDefinitionsQuery : IQuery<List<DataTableDefinitionSummaryDto>>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Reads one active table definition.</summary>
/// <param name="TableKey">The table identifier.</param>
public record GetDataTableDefinitionQuery(string TableKey) : IQuery<DataTableDefinitionDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Reads the status of an export request owned by the user.</summary>
/// <param name="RequestId">The export request identifier.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTableExportStatusQuery(Guid RequestId, int UserId)
    : IQuery<DataTableExportStatusDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Reads the downloadable CSV of a completed export request owned by the user.</summary>
/// <param name="RequestId">The export request identifier.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTableExportDownloadQuery(Guid RequestId, int UserId)
    : IQuery<DataTableExportDownload>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Reads one user's stored preferences for a table.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTablePreferencesQuery(string TableKey, int UserId)
    : IQuery<DataTablePreferencesResponseDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Saves one user's preferences with optimistic concurrency.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Request">The save request.</param>
public record SaveDataTablePreferencesCommand(string TableKey, int UserId, SaveDataTablePreferencesRequestDto Request)
    : ICommand<DataTablePreferencesResponseDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Deletes one user's stored preferences.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record DeleteDataTablePreferencesCommand(string TableKey, int UserId)
    : ICommand<Unit>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Lists the views accessible to the user for a table: owned views plus shared views.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
public record GetDataTableViewsQuery(string TableKey, int UserId)
    : IQuery<List<DataTableViewDto>>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Reads one view owned by the user or shared with them.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Id">The view identifier.</param>
public record GetDataTableViewQuery(string TableKey, int UserId, int Id)
    : IQuery<DataTableViewDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Creates a view; it is shared with all authenticated users when IsShared is true.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Request">The view payload.</param>
public record CreateDataTableViewCommand(string TableKey, int UserId, SaveDataTableViewRequestDto Request)
    : ICommand<DataTableViewDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Updates a view owned by the user, including its sharing flag.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Id">The view identifier.</param>
/// <param name="Request">The view payload.</param>
public record UpdateDataTableViewCommand(string TableKey, int UserId, int Id, SaveDataTableViewRequestDto Request)
    : ICommand<DataTableViewDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Deletes a view owned by the user.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Id">The view identifier.</param>
public record DeleteDataTableViewCommand(string TableKey, int UserId, int Id)
    : ICommand<Unit>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Marks a view owned by the user as the user's default for the table.</summary>
/// <param name="TableKey">The table key.</param>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Id">The view identifier.</param>
public record SetDefaultDataTableViewCommand(string TableKey, int UserId, int Id)
    : ICommand<DataTableViewDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}

/// <summary>Creates an export request.</summary>
/// <param name="UserId">The authenticated user identifier.</param>
/// <param name="Request">The export request.</param>
public record CreateDataTableExportCommand(int UserId, DataTableExportRequestDto Request)
    : ICommand<DataTableExportResponseDto>
{
    public OrganizationGridDemand? OrganizationScope { get; init; }
}
