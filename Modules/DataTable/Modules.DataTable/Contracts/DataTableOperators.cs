namespace Modules.DataTable.Contracts;

/// <summary>
/// Default filter operators per column data type and the resolution of configured operator lists.
/// </summary>
public static class DataTableOperators
{
    private static readonly IReadOnlyList<string> TextOperators =
        ["equals", "notEquals", "contains", "notContains", "startsWith", "endsWith", "isEmpty", "isNotEmpty"];

    private static readonly IReadOnlyList<string> NumericOperators =
        ["equals", "notEquals", "greaterThan", "greaterThanOrEqual", "lessThan", "lessThanOrEqual", "between"];

    private static readonly IReadOnlyList<string> DateOperators =
        ["equals", "before", "after", "between", "isToday", "isThisMonth"];

    private static readonly IReadOnlyList<string> TimeOperators =
        ["equals", "before", "after", "between"];

    private static readonly IReadOnlyList<string> BooleanOperators =
        ["isTrue", "isFalse"];

    private static readonly IReadOnlyList<string> EnumOperators =
        ["equals", "notEquals", "in", "notIn"];

    /// <summary>Returns the default operators for a column data type.</summary>
    /// <param name="dataType">The data type identifier.</param>
    /// <returns>The default operator identifiers; empty when the type has no filters.</returns>
    public static IReadOnlyList<string> Defaults(string? dataType) =>
        (dataType ?? string.Empty).ToLowerInvariant() switch
        {
            "string" => TextOperators,
            "integer" or "decimal" or "number" or "currency" or "percentage" => NumericOperators,
            "date" or "datetime" => DateOperators,
            "time" => TimeOperators,
            "boolean" => BooleanOperators,
            "enum" or "status" => EnumOperators,
            _ => []
        };

    /// <summary>Resolves the effective operator list for a column.</summary>
    /// <param name="dataType">The column data type.</param>
    /// <param name="configured">The configured operators, or <c>null</c> to use the type defaults.</param>
    /// <returns>The configured list when present; otherwise the defaults for the data type.</returns>
    public static List<string> Resolve(string? dataType, List<string>? configured) =>
        configured is not null ? [.. configured] : [.. Defaults(dataType)];
}
