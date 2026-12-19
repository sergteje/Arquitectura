namespace Modules.DataTable.Policies;

/// <summary>
/// Decides which table keys the DataTable module may expose through its endpoints.
/// </summary>
public interface ITableExposurePolicy
{
    /// <summary>
    /// Determines whether a table key is registered and may be read, saved or exported.
    /// </summary>
    /// <param name="tableKey">The table identifier supplied by the caller.</param>
    /// <returns><c>true</c> when the key may be exposed; otherwise <c>false</c>.</returns>
    bool IsExposed(string tableKey);
}
