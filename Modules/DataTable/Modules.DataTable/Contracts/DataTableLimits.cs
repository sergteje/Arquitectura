namespace Modules.DataTable.Contracts;

/// <summary>
/// Shared bounds for DataTable requests and persisted preferences.
/// </summary>
public static class DataTableLimits
{
    /// <summary>The smallest allowed page size.</summary>
    public const int MinPageSize = 1;

    /// <summary>The largest page size accepted while no per-definition limit exists.</summary>
    public const int MaxPageSize = 100;
}
