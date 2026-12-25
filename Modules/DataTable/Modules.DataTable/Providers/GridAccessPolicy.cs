namespace Modules.DataTable.Providers;

/// <summary>Fail-closed access policy for the currently supported shared authenticated dataset.</summary>
/// <remarks>
/// Only the reviewed WeatherForecasts projection is exposed. Protected or user-specific datasets
/// must not be added here until the provider contract carries trusted caller context and enforces
/// row/column authorization before querying, grouping, counting and exporting.
/// </remarks>
public static class GridAccessPolicy
{
    private static readonly HashSet<string> WeatherColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Date", "TemperatureC", "Summary", "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy"
    };

    /// <summary>Determines whether a dataset is explicitly approved for every authenticated caller.</summary>
    public static bool IsSharedTable(string? tableKey) =>
        string.Equals(tableKey, "WeatherForecasts", StringComparison.OrdinalIgnoreCase);

    /// <summary>Determines whether a column belongs to the reviewed shared projection.</summary>
    public static bool IsSharedColumn(string? tableKey, string columnKey) =>
        IsSharedTable(tableKey) && WeatherColumns.Contains(columnKey);

    /// <summary>Identifies the two non-data keys used by grouped query results.</summary>
    public static bool IsGroupMetadata(string key) => key is "__count" or "__level";
}
