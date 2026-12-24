using System.Text.Json;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>
/// Shape detection and filter-array helpers shared by the export command validator and handler so the
/// legacy object-filter shape and the S11 query shape remain distinguishable.
/// </summary>
public static class DataTableExportShapeRules
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Determines whether the request carries S11 query-shape properties instead of the legacy shape.</summary>
    /// <param name="request">The export request.</param>
    /// <returns><c>true</c> when the request follows the S11 query shape.</returns>
    public static bool IsQueryShape(DataTableExportRequestDto request) =>
        request.HasQueryShapeProperties
        || request.Page is not null
        || request.PageSize is not null
        || request.Search is not null
        || request.Sorting is not null
        || request.FilterGroup is not null
        || request.AllFiltered
        || IsFilterArray(request.Filters);

    /// <summary>Determines whether the filters value is a JSON array.</summary>
    /// <param name="filters">The raw filters value.</param>
    /// <returns><c>true</c> when the value is an array.</returns>
    public static bool IsFilterArray(JsonElement? filters) =>
        filters is { } value && value.ValueKind == JsonValueKind.Array;

    /// <summary>Counts entries in a filter array, or returns <c>-1</c> when the value is not an array.</summary>
    /// <param name="filters">The raw filters value.</param>
    /// <returns>The array length or <c>-1</c>.</returns>
    public static int FilterArrayCount(JsonElement? filters) =>
        filters is { } value && value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : -1;

    /// <summary>Counts properties in a legacy filter object.</summary>
    /// <param name="filters">The raw filters value.</param>
    /// <returns>The object property count, or <c>0</c> when the value is not an object.</returns>
    public static int LegacyFilterCount(JsonElement? filters) =>
        filters is { } value && value.ValueKind == JsonValueKind.Object
            ? value.EnumerateObject().Count()
            : 0;

    /// <summary>Deserializes a filter array, allowing null entries so validators can report them.</summary>
    /// <param name="filters">The raw filters value.</param>
    /// <param name="result">The parsed filters when successful.</param>
    /// <returns><c>true</c> when the value is an array and deserializes.</returns>
    public static bool TryReadFilterArray(JsonElement? filters, out List<DataTableFilterDto?>? result)
    {
        result = null;
        if (filters is not { } value || value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        try
        {
            result = JsonSerializer.Deserialize<List<DataTableFilterDto?>>(value.GetRawText(), JsonOptions);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
