namespace Modules.DataTable.Contracts;

/// <summary>Stored preferences document returned to grid clients.</summary>
public class DataTablePreferencesDto
{
    /// <summary>Gets or sets the column preferences.</summary>
    public List<DataTableColumnPreferenceDto> Columns { get; init; } = [];

    /// <summary>Gets or sets the preferred sorting entries.</summary>
    public List<DataTableSortDto> Sorting { get; init; } = [];

    /// <summary>Gets or sets the row density.</summary>
    public string Density { get; init; } = "comfortable";

    /// <summary>Gets or sets the page size.</summary>
    public int PageSize { get; init; } = 20;
}

/// <summary>Preference entry for one column.</summary>
public class DataTableColumnPreferenceDto
{
    /// <summary>Gets or sets the column key.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the column is visible.</summary>
    public bool Visible { get; init; } = true;

    /// <summary>Gets or sets the display order.</summary>
    public int Order { get; init; }

    /// <summary>Gets or sets the optional width.</summary>
    public int? Width { get; init; }

    /// <summary>Gets or sets the optional pinned side (<c>left</c>, <c>right</c> or <c>null</c>).</summary>
    public string? Pinned { get; init; }
}

/// <summary>PUT body for saving preferences with optimistic concurrency.</summary>
public class SaveDataTablePreferencesRequestDto
{
    /// <summary>Gets or sets the schema version (must be 1).</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Gets or sets the expected current revision (0 when nothing is stored).</summary>
    public int ExpectedRevision { get; init; }

    /// <summary>Gets or sets the preferences document.</summary>
    public DataTablePreferencesDto? Preferences { get; init; }
}

/// <summary>Preferences envelope returned by the preferences endpoints.</summary>
public class DataTablePreferencesResponseDto
{
    /// <summary>Gets or sets the schema version.</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Gets or sets the current revision (0 when nothing is stored).</summary>
    public int Revision { get; init; }

    /// <summary>Gets or sets the last update instant (UTC).</summary>
    public DateTime? UpdatedAt { get; init; }

    /// <summary>Gets or sets the stored preferences, or <c>null</c> when none are stored.</summary>
    public DataTablePreferencesDto? Preferences { get; init; }
}
