namespace Modules.DataTable.Policies;

/// <summary>
/// Allow-list of table keys exposed by the DataTable endpoints. It is the safe baseline until the
/// per-grid data providers own the registry, so a metadata row such as the removed <c>Users</c>
/// definition never becomes a readable table.
/// </summary>
public sealed class TableExposurePolicy : ITableExposurePolicy
{
    private static readonly HashSet<string> ExposedTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "WeatherForecasts"
    };

    /// <inheritdoc />
    public bool IsExposed(string tableKey) =>
        !string.IsNullOrWhiteSpace(tableKey) && ExposedTables.Contains(tableKey);
}
