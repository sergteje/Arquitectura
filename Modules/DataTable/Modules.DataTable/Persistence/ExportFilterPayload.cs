using System.Text.Json;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Persistence;

/// <summary>Encodes export filters without changing the array format of flat requests.</summary>
public static class ExportFilterPayload
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Serializes a flat array or a tree envelope for the export job.</summary>
    public static string Write(DataTableQueryRequestDto query) =>
        query.FilterGroup is { } group
            ? JsonSerializer.Serialize(new GroupedFilters { Filters = query.Filters, FilterGroup = group }, JsonOptions)
            : JsonSerializer.Serialize(query.Filters, JsonOptions);

    /// <summary>Restores filters from either supported persisted format.</summary>
    public static (List<DataTableFilterDto> Filters, DataTableFilterGroupDto? Group) Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ([], null);
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return (root.Deserialize<List<DataTableFilterDto>>(JsonOptions) ?? [], null);
        }

        var grouped = root.Deserialize<GroupedFilters>(JsonOptions);
        if (grouped?.Filters is null || grouped.FilterGroup is null)
        {
            throw new JsonException("The stored grouped export filter payload is invalid.");
        }

        return (grouped.Filters, grouped.FilterGroup);
    }

    private sealed class GroupedFilters
    {
        public required List<DataTableFilterDto> Filters { get; init; }
        public required DataTableFilterGroupDto FilterGroup { get; init; }
    }
}
