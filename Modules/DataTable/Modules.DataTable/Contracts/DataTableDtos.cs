using System.Text.Json;
using System.Text.Json.Serialization;

namespace Modules.DataTable.Contracts;

/// <summary>Supported grid export file formats.</summary>
public static class DataTableExportFormats
{
    /// <summary>Comma-separated values; the compatibility default.</summary>
    public const string Csv = "csv";
    /// <summary>Excel Open XML workbook.</summary>
    public const string Xlsx = "xlsx";

    /// <summary>Checks an explicit format without silently falling back to CSV.</summary>
    public static bool IsSupported(string? format) => format is Csv or Xlsx;
}

/// <summary>Export request (legacy object filters or S11 query shape plus <see cref="AllFiltered"/>).</summary>
public class DataTableExportRequestDto
{
    private JsonElement? _filters;
    private string? _search;
    private List<DataTableSortDto>? _sorting;
    private int? _page;
    private int? _pageSize;
    private bool _allFiltered;
    private bool _hasQueryShapeProperties;

    /// <summary>Gets or sets the table key.</summary>
    public string TableKey { get; init; } = string.Empty;

    /// <summary>Gets the requested file format: csv (default) or xlsx.</summary>
    public string Format { get; init; } = DataTableExportFormats.Csv;

    /// <summary>Gets or sets the filters: a legacy object map or an S11 filter array.</summary>
    public JsonElement? Filters
    {
        get => _filters;
        init => _filters = value;
    }

    /// <summary>Gets the optional nested group for a query-shaped export request.</summary>
    public DataTableFilterGroupDto? FilterGroup { get; init; }

    /// <summary>Gets or sets the legacy sort column.</summary>
    public string? SortColumn { get; init; }

    /// <summary>Gets or sets the legacy sort direction.</summary>
    public string SortDirection { get; init; } = "asc";

    /// <summary>Gets or sets the one-based page number.</summary>
    public int? Page
    {
        get => _page;
        init
        {
            _page = value;
            _hasQueryShapeProperties = true;
        }
    }

    /// <summary>Gets or sets the page size.</summary>
    public int? PageSize
    {
        get => _pageSize;
        init
        {
            _pageSize = value;
            _hasQueryShapeProperties = true;
        }
    }

    /// <summary>Gets or sets the optional global search text.</summary>
    public string? Search
    {
        get => _search;
        init
        {
            _search = value;
            _hasQueryShapeProperties = true;
        }
    }

    /// <summary>Gets or sets the sort entries.</summary>
    public List<DataTableSortDto>? Sorting
    {
        get => _sorting;
        init
        {
            _sorting = value;
            _hasQueryShapeProperties = true;
        }
    }

    /// <summary>Gets or sets a value indicating whether to export the entire filtered set instead of one page.</summary>
    public bool AllFiltered
    {
        get => _allFiltered;
        init
        {
            _allFiltered = value;
            _hasQueryShapeProperties = true;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the bound JSON payload carried S11 query-shape properties
    /// (including explicit nulls for <see cref="Sorting"/>, <see cref="Page"/>, <see cref="PageSize"/>,
    /// <see cref="Search"/> or <see cref="AllFiltered"/>).
    /// </summary>
    [JsonIgnore]
    public bool HasQueryShapeProperties
    {
        get => _hasQueryShapeProperties;
        init => _hasQueryShapeProperties = value;
    }
}

/// <summary>Export acknowledgement.</summary>
public class DataTableExportResponseDto
{
    /// <summary>Gets or sets the export request identifier.</summary>
    public Guid RequestId { get; init; }

    /// <summary>Gets or sets the human-readable message.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Gets or sets the optional download URL.</summary>
    public string? DownloadUrl { get; init; }

    /// <summary>Gets or sets the optional file name.</summary>
    public string? FileName { get; init; }
}

/// <summary>Status of an export request owned by the caller.</summary>
public class DataTableExportStatusDto
{
    /// <summary>Gets or sets the export request identifier.</summary>
    public Guid RequestId { get; init; }

    /// <summary>Gets or sets the request status (<c>Pending</c>, <c>Processing</c>, <c>Completed</c> or <c>Failed</c>).</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>Gets or sets the produced file name when available.</summary>
    public string? FileName { get; init; }

    /// <summary>Gets or sets the optional download URL.</summary>
    public string? DownloadUrl { get; init; }

    /// <summary>Gets or sets the failure message when the export failed.</summary>
    public string? Error { get; init; }
}

/// <summary>Downloadable file produced by a completed export request.</summary>
/// <param name="Content">The file content stream.</param>
/// <param name="FileName">The download file name.</param>
/// <param name="ContentType">The response content type.</param>
public sealed record DataTableExportDownload(Stream Content, string FileName, string ContentType);
