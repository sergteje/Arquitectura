namespace Modules.DataTable.Providers;

/// <summary>Resolves the data provider registered for a table key.</summary>
public interface IGridDataProviderRegistry
{
    /// <summary>Determines whether a grid has a registered provider.</summary>
    /// <param name="tableKey">The table key.</param>
    /// <returns><c>true</c> when a provider is registered for the key.</returns>
    bool IsRegistered(string? tableKey);

    /// <summary>Resolves the provider for a table key.</summary>
    /// <param name="tableKey">The table key.</param>
    /// <returns>The provider, or <c>null</c> when the key is not registered.</returns>
    IGridDataProvider? Resolve(string? tableKey);
}
