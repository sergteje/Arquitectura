using System.Text.Json;

namespace Modules.DataTable.Contracts;

/// <summary>Request for one page of grid data.</summary>
public class DataTableQueryRequestDto
{
    /// <summary>Gets or sets the one-based page number.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Gets or sets the page size.</summary>
    public int PageSize { get; init; } = 20;

    /// <summary>Gets or sets the optional global search text.</summary>
    public string? Search { get; init; }

    /// <summary>Gets or sets the sort entries.</summary>
    public List<DataTableSortDto> Sorting { get; init; } = [];

    /// <summary>Gets or sets the filter entries.</summary>
    public List<DataTableFilterDto> Filters { get; init; } = [];

    /// <summary>Gets or sets the optional column key to group rows by.</summary>
    public string? GroupBy { get; init; }
}

/// <summary>One sort entry of a grid data request.</summary>
public class DataTableSortDto
{
    /// <summary>Gets or sets the column key.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the sort is descending.</summary>
    public bool Desc { get; init; }
}

/// <summary>One filter entry of a grid data request.</summary>
public class DataTableFilterDto
{
    /// <summary>Gets or sets the column key.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Gets or sets the operator identifier.</summary>
    public string Operator { get; init; } = string.Empty;

    /// <summary>Gets or sets the optional JSON filter value.</summary>
    public JsonElement? Value { get; init; }
}
