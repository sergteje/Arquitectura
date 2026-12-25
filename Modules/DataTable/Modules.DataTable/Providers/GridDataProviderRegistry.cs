namespace Modules.DataTable.Providers;

/// <summary>Case-insensitive provider registry keyed by table key.</summary>
public sealed class GridDataProviderRegistry : IGridDataProviderRegistry
{
    private readonly Dictionary<string, IGridDataProvider> _providers;

    /// <summary>Initializes the registry from the registered providers.</summary>
    /// <param name="providers">The providers registered in the container.</param>
    public GridDataProviderRegistry(IEnumerable<IGridDataProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        _providers = new Dictionary<string, IGridDataProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            _providers.Add(provider.TableKey, provider);
        }
    }

    /// <inheritdoc />
    public bool IsRegistered(string? tableKey) =>
        tableKey is not null && GridAccessPolicy.IsSharedTable(tableKey) && _providers.ContainsKey(tableKey);

    /// <inheritdoc />
    public IGridDataProvider? Resolve(string? tableKey) =>
        tableKey is null || !GridAccessPolicy.IsSharedTable(tableKey) ? null : _providers.GetValueOrDefault(tableKey);
}
