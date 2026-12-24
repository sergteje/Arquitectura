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

    /// <summary>The maximum length of the global search text.</summary>
    public const int MaxSearchLength = 200;

    /// <summary>The maximum number of sort entries in one request.</summary>
    public const int MaxSorting = 5;

    /// <summary>The maximum number of filter entries in one request.</summary>
    public const int MaxFilters = 20;

    /// <summary>The maximum number of ordered grouping columns in one request.</summary>
    public const int MaxGroupBy = 3;

    /// <summary>The maximum length of one grouping column key.</summary>
    public const int MaxGroupByColumnLength = 100;

    /// <summary>The maximum depth of a filter group tree, counting the root as level one.</summary>
    public const int MaxFilterGroupDepth = 4;

    /// <summary>The maximum number of groups in one filter group tree.</summary>
    public const int MaxFilterGroups = 20;
}
