using System.Text.Json;
using System.Text.Json.Serialization;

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

    /// <summary>Gets the optional nested filter group, ANDed with the flat filters.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DataTableFilterGroupDto? FilterGroup { get; init; }

    /// <summary>Gets or sets the optional ordered group column keys.</summary>
    [JsonConverter(typeof(GroupByJsonConverter))]
    public List<string>? GroupBy { get; init; }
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

/// <summary>Combines filter rules and child groups with the same boolean operator.</summary>
public sealed class DataTableFilterGroupDto
{
    /// <summary>Gets the group operator: <c>and</c> or <c>or</c>.</summary>
    public string Operator { get; init; } = string.Empty;

    /// <summary>Gets the filter rules that belong directly to this group.</summary>
    public List<DataTableFilterDto> Filters { get; init; } = [];

    /// <summary>Gets the nested groups that belong directly to this group.</summary>
    public List<DataTableFilterGroupDto> Groups { get; init; } = [];
}
