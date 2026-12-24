using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>
/// Definition-aware validation for view configurations: optional aspects are validated with the same rules
/// as preferences and data requests, while omitted aspects inherit the user's preferences.
/// </summary>
internal static class DataTableViewRules
{
    private static readonly HashSet<string> AllowedDensities =
        new(StringComparer.OrdinalIgnoreCase) { "comfortable", "compact", "spacious" };

    private static readonly HashSet<string> AllowedPinned =
        new(StringComparer.OrdinalIgnoreCase) { "left", "right" };

    /// <summary>Validates a view configuration against the resolved definition.</summary>
    /// <param name="configuration">The view configuration.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A validation error, or <c>null</c> when the configuration is valid.</returns>
    public static Error? Validate(DataTableViewConfigurationDto? configuration, DataTableDefinitionDto definition)
    {
        if (configuration is null || configuration.SchemaVersion != 1)
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (configuration.Density is { } density
            && (string.IsNullOrWhiteSpace(density) || !AllowedDensities.Contains(density)))
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (configuration.PageSize is { } pageSize
            && (pageSize < 1 || pageSize > definition.MaxPageSize))
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (!string.IsNullOrWhiteSpace(configuration.Search) && !definition.Capabilities.GlobalSearch)
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (!string.IsNullOrWhiteSpace(configuration.GroupBy)
            && !definition.Columns.Any(column => string.Equals(
                column.Key,
                configuration.GroupBy.Trim(),
                StringComparison.OrdinalIgnoreCase)))
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (!string.IsNullOrWhiteSpace(configuration.GroupBy)
            && configuration.Sorting is { Count: > 0 }
            && configuration.Sorting.Any(sort => !string.Equals(
                sort.Id,
                configuration.GroupBy.Trim(),
                StringComparison.OrdinalIgnoreCase)))
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if (configuration.Columns is not null)
        {
            var columnsByKey = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenOrders = new HashSet<int>();

            foreach (var column in configuration.Columns)
            {
                if (column is null || string.IsNullOrWhiteSpace(column.Key)
                    || !columnsByKey.TryGetValue(column.Key, out var definitionColumn))
                {
                    return DataTableErrors.InvalidViewConfiguration();
                }

                if (!seenKeys.Add(column.Key) || !seenOrders.Add(column.Order))
                {
                    return DataTableErrors.InvalidViewConfiguration();
                }

                if (column.Width is { } width
                    && (width <= 0
                        || (definitionColumn.MinWidth is { } minWidth && width < minWidth)
                        || (definitionColumn.MaxWidth is { } maxWidth && width > maxWidth)))
                {
                    return DataTableErrors.InvalidViewConfiguration();
                }

                if (column.Pinned is { } pinned && !AllowedPinned.Contains(pinned))
                {
                    return DataTableErrors.InvalidViewConfiguration();
                }
            }
        }

        if (configuration.Sorting is not null
            && DataTableQueryRules.ValidateSorting(configuration.Sorting, definition) is not null)
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        if ((configuration.Filters is not null || configuration.FilterGroup is not null)
            && DataTableQueryRules.ValidateFilters(configuration.Filters ?? [], definition, configuration.FilterGroup) is not null)
        {
            return DataTableErrors.InvalidViewConfiguration();
        }

        return null;
    }
}
