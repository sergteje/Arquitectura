using Modules.DataTable.Contracts;

namespace Modules.DataTable.Persistence;

/// <summary>Canonical export request payload persisted before the background job runs.</summary>
/// <param name="FiltersJson">The canonical S11 filter array JSON.</param>
/// <param name="Search">The optional global search text.</param>
/// <param name="SortingJson">The canonical sort entry array JSON.</param>
/// <param name="Page">The one-based page number.</param>
/// <param name="PageSize">The page size.</param>
/// <param name="AllFiltered">Whether the whole filtered set is exported instead of one page.</param>
/// <param name="SortColumn">The legacy sort column (kept for audit).</param>
/// <param name="SortDirection">The legacy sort direction (kept for audit).</param>
/// <param name="Format">The requested file format (csv or xlsx).</param>
public sealed record ExportRequestPayload(
    string FiltersJson,
    string? Search,
    string SortingJson,
    int? Page,
    int? PageSize,
    bool AllFiltered,
    string? SortColumn,
    string? SortDirection,
    string Format = DataTableExportFormats.Csv);

/// <summary>Persisted export request row used by the worker and the status endpoint.</summary>
/// <param name="RequestId">The export request identifier.</param>
/// <param name="TableKey">The table identifier.</param>
/// <param name="Status">The request status.</param>
/// <param name="FiltersJson">The canonical filter array JSON.</param>
/// <param name="Search">The optional global search text.</param>
/// <param name="SortingJson">The canonical sort array JSON.</param>
/// <param name="Page">The requested page number.</param>
/// <param name="PageSize">The requested page size.</param>
/// <param name="AllFiltered">Whether the whole filtered set is exported.</param>
/// <param name="SortColumn">The legacy sort column.</param>
/// <param name="SortDirection">The legacy sort direction.</param>
/// <param name="FileName">The produced file name.</param>
/// <param name="FilePath">The produced file path.</param>
/// <param name="ErrorMessage">The failure message.</param>
/// <param name="CreatedAt">The creation instant (UTC).</param>
/// <param name="CompletedAt">The completion instant (UTC).</param>
/// <param name="ExpiresAt">The expiry instant (UTC).</param>
/// <param name="Format">The persisted file format (csv or xlsx).</param>
public sealed record ExportRequestRecord(
    Guid RequestId,
    string TableKey,
    string Status,
    string FiltersJson,
    string? Search,
    string SortingJson,
    int? Page,
    int? PageSize,
    bool AllFiltered,
    string? SortColumn,
    string? SortDirection,
    string? FileName,
    string? FilePath,
    string? ErrorMessage,
    DateTime? CreatedAt,
    DateTime? CompletedAt,
    DateTime? ExpiresAt = null,
    string Format = DataTableExportFormats.Csv,
    long? OrganizationId = null,
    byte AccessMask = 0,
    int? ActorUserId = null,
    string? TraceParent = null);

/// <summary>One persisted export intent reserved for dispatch.</summary>
public sealed record ExportDispatch(Guid RequestId, int UserId);
