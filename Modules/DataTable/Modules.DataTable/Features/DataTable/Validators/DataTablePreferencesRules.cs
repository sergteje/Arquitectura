using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>
/// Definition-aware validation for preference documents: column keys and order, widths, pinned sides,
/// density, page size and preferred sorting.
/// </summary>
internal static class DataTablePreferencesRules
{
    private static readonly HashSet<string> AllowedDensities =
        new(StringComparer.OrdinalIgnoreCase) { "comfortable", "compact", "spacious" };

    private static readonly HashSet<string> AllowedPinned =
        new(StringComparer.OrdinalIgnoreCase) { "left", "right" };

    /// <summary>Validates a preferences document against the resolved definition.</summary>
    /// <param name="preferences">The preferences document.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A validation error, or <c>null</c> when the document is valid.</returns>
    public static Error? Validate(DataTablePreferencesDto? preferences, DataTableDefinitionDto definition)
    {
        if (preferences is null || preferences.Columns is null || preferences.Sorting is null)
        {
            return DataTableErrors.InvalidPreferences();
        }

        if (string.IsNullOrWhiteSpace(preferences.Density) || !AllowedDensities.Contains(preferences.Density))
        {
            return DataTableErrors.InvalidPreferences();
        }

        if (preferences.PageSize < 1 || preferences.PageSize > definition.MaxPageSize)
        {
            return DataTableErrors.InvalidPreferences();
        }

        var columnsByKey = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenOrders = new HashSet<int>();
        foreach (var column in preferences.Columns)
        {
            if (column is null || string.IsNullOrWhiteSpace(column.Key)
                || !columnsByKey.TryGetValue(column.Key, out var definitionColumn))
            {
                return DataTableErrors.InvalidPreferences();
            }

            if (!seenKeys.Add(column.Key) || !seenOrders.Add(column.Order))
            {
                return DataTableErrors.InvalidPreferences();
            }

            if (column.Width is { } width)
            {
                if (width <= 0
                    || (definitionColumn.MinWidth is { } minWidth && width < minWidth)
                    || (definitionColumn.MaxWidth is { } maxWidth && width > maxWidth))
                {
                    return DataTableErrors.InvalidPreferences();
                }
            }

            if (column.Pinned is { } pinned && !AllowedPinned.Contains(pinned))
            {
                return DataTableErrors.InvalidPreferences();
            }
        }

        var sortIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sort in preferences.Sorting)
        {
            if (sort is null || string.IsNullOrWhiteSpace(sort.Id)
                || !columnsByKey.TryGetValue(sort.Id, out var sortColumn)
                || !sortColumn.Sortable)
            {
                return DataTableErrors.InvalidPreferences();
            }

            if (!sortIds.Add(sort.Id))
            {
                return DataTableErrors.InvalidPreferences();
            }
        }

        return null;
    }
}
