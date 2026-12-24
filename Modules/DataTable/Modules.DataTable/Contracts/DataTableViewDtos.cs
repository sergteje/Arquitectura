using System.Text.Json.Serialization;

namespace Modules.DataTable.Contracts;

/// <summary>View configuration document; omitted aspects inherit the user's preferences.</summary>
public class DataTableViewConfigurationDto
{
    /// <summary>Gets or sets the schema version (must be 1).</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Gets or sets the optional filters.</summary>
    public List<DataTableFilterDto>? Filters { get; init; }

    /// <summary>Gets the optional nested filter group for the saved view.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DataTableFilterGroupDto? FilterGroup { get; init; }

    /// <summary>Gets or sets the optional search text.</summary>
    public string? Search { get; init; }

    /// <summary>Gets or sets the optional preferred sorting.</summary>
    public List<DataTableSortDto>? Sorting { get; init; }

    /// <summary>Gets the optional ordered group column keys.</summary>
    [JsonConverter(typeof(GroupByJsonConverter))]
    public List<string>? GroupBy { get; init; }

    /// <summary>Gets or sets the optional column preferences.</summary>
    public List<DataTableColumnPreferenceDto>? Columns { get; init; }

    /// <summary>Gets or sets the optional row density.</summary>
    public string? Density { get; init; }

    /// <summary>Gets or sets the optional page size.</summary>
    public int? PageSize { get; init; }
}

/// <summary>Saved view returned by the views endpoints.</summary>
/// <param name="Id">The view identifier.</param>
/// <param name="TableKey">The table identifier.</param>
/// <param name="Name">The view name.</param>
/// <param name="Description">The optional description.</param>
/// <param name="Configuration">The stored view configuration.</param>
/// <param name="IsDefault">Whether this view is the requesting user's default for the table (false for views owned by others).</param>
/// <param name="IsShared">Whether the view is shared with all authenticated users of the table.</param>
/// <param name="IsOwner">Whether the requesting user owns the view; non-owners have read-only access.</param>
/// <param name="CreatedAt">The creation instant (UTC).</param>
/// <param name="UpdatedAt">The last update instant (UTC).</param>
public record DataTableViewDto(
    int Id,
    string TableKey,
    string Name,
    string? Description,
    DataTableViewConfigurationDto Configuration,
    bool IsDefault,
    bool IsShared,
    bool IsOwner,
    DateTime? CreatedAt,
    DateTime? UpdatedAt);

/// <summary>POST/PUT body for creating or updating a view.</summary>
public class SaveDataTableViewRequestDto
{
    /// <summary>Gets or sets the view name (unique per user and table).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets or sets the optional description.</summary>
    public string? Description { get; init; }

    /// <summary>Gets or sets the view configuration.</summary>
    public DataTableViewConfigurationDto? Configuration { get; init; }

    /// <summary>Gets or sets a value indicating whether the view is shared with all authenticated users of the table.</summary>
    public bool IsShared { get; init; }
}
