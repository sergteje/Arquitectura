using System.Text.Json;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Providers;

/// <summary>Builds the validated aggregate plan passed to a grid provider.</summary>
public static class GridAggregatePlan
{
    private static readonly HashSet<string> NumericDataTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "integer", "decimal", "number", "currency", "percentage"
    };

    private static readonly HashSet<string> AllowedFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "avg", "sum", "min", "max"
    };

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Builds the aggregate plan from column metadata.</summary>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A JSON array of <c>{ column, function }</c> entries.</returns>
    public static string Build(DataTableDefinitionDto definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var entries = new List<AggregateEntry>();
        foreach (var column in definition.Columns)
        {
            if (!NumericDataTypes.Contains(column.DataType)
                || column.Metadata is not { } metadata
                || metadata.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? function = null;
            foreach (var property in metadata.EnumerateObject())
            {
                if (string.Equals(property.Name, "aggregate", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String)
                {
                    function = property.Value.GetString()?.Trim().ToLowerInvariant();
                    break;
                }
            }

            if (function is null || !AllowedFunctions.Contains(function))
            {
                continue;
            }

            entries.Add(new AggregateEntry(column.Key, function));
        }

        return JsonSerializer.Serialize(entries, JsonOptions);
    }

    private sealed record AggregateEntry(string Column, string Function);
}
